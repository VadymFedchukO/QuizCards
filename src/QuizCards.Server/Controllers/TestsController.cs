using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>Створення, редагування, перегляд тестів, аналітика та початок проходження.</summary>
[Route("api/tests")]
public class TestsController(AppDbContext db, AttemptService attempts, TestPasswordVault vault) : ApiControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TestDetailsDto>> Get(Guid id)
    {
        var t = await db.Tests.Include(x => x.Author).Include(x => x.Questions).FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (!await CanViewAsync(t)) return Forbidden();

        if (await IsLockedAsync(t))
            return new TestDetailsDto
            {
                Id = t.Id,
                Title = t.Title,
                AuthorName = t.Author.DisplayName,
                Visibility = t.Visibility,
                CreatedAt = t.CreatedAt,
                Locked = true
            };

        var mine = await db.Attempts.Where(a => a.TestId == id && a.UserId == UserId).ToListAsync();
        return new TestDetailsDto
        {
            Id = t.Id,
            Title = t.Title,
            Description = t.Description,
            Topic = t.Topic,
            CoverUrl = t.CoverUrl,
            AuthorName = t.Author.DisplayName,
            QuestionCount = t.Questions.Count,
            Visibility = t.Visibility,
            CreatedAt = t.CreatedAt,
            IsMine = t.AuthorId == UserId,
            IsSaved = await db.SavedItems.AnyAsync(s => s.UserId == UserId && s.TestId == id),
            AccessCode = t.AuthorId == UserId ? t.AccessCode : "",
            TimeLimitSeconds = t.TimeLimitSeconds,
            MaxAttempts = t.MaxAttempts,
            AttemptsUsed = mine.Count,
            InProgressAttemptId = mine.FirstOrDefault(a => a.Status == AttemptStatus.InProgress)?.Id,
            HasPassword = t.AuthorId == UserId && t.PasswordHash != null,
            Password = t.AuthorId == UserId ? vault.TryUnprotect(t.PasswordEncrypted) : null
        };
    }

    /// <summary>Пошук тесту за кодом доступу (для режиму «За посиланням»).</summary>
    [HttpGet("code/{code}")]
    public async Task<ActionResult<Guid>> ByCode(string code)
    {
        var t = await db.Tests.FirstOrDefaultAsync(x => x.AccessCode == code.Trim().ToUpper());
        if (t is null || !await CanViewAsync(t)) return NotFoundError("Тест з таким кодом не знайдено");
        return t.Id;
    }

    [HttpGet("{id:guid}/edit")]
    public async Task<ActionResult<TestEditDto>> GetForEdit(Guid id)
    {
        var t = await attempts.LoadTestAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (t.AuthorId != UserId) return Forbidden();
        return TestLogic.ToEditDto(t);
    }

    [HttpPost]
    public async Task<ActionResult<Guid>> Create(TestEditDto dto)
    {
        if (TestLogic.Validate(dto) is string err) return Error(err);
        if (!RoleRules.CanUse(await db.RoleOfAsync(UserId), dto.Visibility)) return Error(RoleRules.PublishError);

        var t = new Test { AuthorId = UserId, AccessCode = await UniqueCodeAsync() };
        TestLogic.Apply(t, dto);
        KeepPasswordCopy(t, dto);
        db.Tests.Add(t);
        await db.SaveChangesAsync();
        return t.Id;
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, TestEditDto dto)
    {
        var t = await attempts.LoadTestAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (t.AuthorId != UserId) return Forbidden();
        if (TestLogic.Validate(dto, t.PasswordHash != null) is string err) return Error(err);
        if (dto.Visibility != t.Visibility && !RoleRules.CanUse(await db.RoleOfAsync(UserId), dto.Visibility))
            return Error(RoleRules.PublishError);

        var oldHash = t.PasswordHash;
        TestLogic.Apply(t, dto);
        KeepPasswordCopy(t, dto);
        // Пароль змінено або знято — раніше видані доступи більше не діють.
        if (t.PasswordHash != oldHash)
            await db.TestAccesses.Where(a => a.TestId == id).ExecuteDeleteAsync();
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var t = await db.Tests.FindAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (t.AuthorId != UserId) return Forbidden();
        db.Tests.Remove(t);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Новий код доступу — старий одразу перестає працювати.</summary>
    [HttpPost("{id:guid}/code")]
    public async Task<ActionResult<string>> RegenerateCode(Guid id)
    {
        var t = await db.Tests.FindAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (t.AuthorId != UserId) return Forbidden();
        t.AccessCode = await UniqueCodeAsync();
        await db.SaveChangesAsync();
        // Явно як JSON ("ABCDEF"): інакше рядок іде як text/plain і клієнт не може його розібрати.
        return new JsonResult(t.AccessCode);
    }

    /// <summary>Копія чужого (або свого) тесту для редагування.</summary>
    [HttpPost("{id:guid}/copy")]
    public async Task<ActionResult<Guid>> Copy(Guid id)
    {
        var t = await attempts.LoadTestAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (!await CanViewAsync(t)) return Forbidden();
        if (await IsLockedAsync(t)) return PasswordRequired();

        var dto = TestLogic.ToEditDto(t);
        dto.Title = "Копія: " + dto.Title;
        dto.Visibility = Visibility.Private;
        foreach (var q in dto.Questions)
        {
            q.Id = null;
            q.Options.ForEach(o => o.Id = null);
        }

        var copy = new Test { AuthorId = UserId, AccessCode = await UniqueCodeAsync() };
        TestLogic.Apply(copy, dto);
        db.Tests.Add(copy);
        await db.SaveChangesAsync();
        return copy.Id;
    }

    /// <summary>Перевірка пароля «Приватного» тесту. Після успіху користувач має доступ до тесту.</summary>
    [HttpPost("{id:guid}/unlock")]
    public async Task<IActionResult> Unlock(Guid id, UnlockDto dto)
    {
        var t = await db.Tests.FindAsync(id);
        if (t is null || !await CanViewAsync(t)) return NotFoundError("Тест не знайдено");
        if (!await IsLockedAsync(t)) return NoContent();

        if (!PasswordHasher.Verify(dto.Password.Trim(), t.PasswordHash!))
        {
            await Task.Delay(500); // уповільнюємо підбір пароля
            return Error("Неправильний пароль.", code: "wrong_password");
        }

        db.TestAccesses.Add(new TestAccess { UserId = UserId, TestId = id });
        await db.TrySaveNewAsync(); // пароль надіслали двічі поспіль — доступ уже записано
        return NoContent();
    }

    [HttpPost("{id:guid}/save")]
    public async Task<IActionResult> Save(Guid id)
    {
        var t = await db.Tests.FindAsync(id);
        if (t is null || !await CanViewAsync(t)) return NotFoundError("Тест не знайдено");
        if (await IsLockedAsync(t)) return PasswordRequired();
        if (!await db.SavedItems.AnyAsync(s => s.UserId == UserId && s.TestId == id))
        {
            db.SavedItems.Add(new SavedItem { UserId = UserId, TestId = id });
            await db.TrySaveNewAsync();
        }
        return NoContent();
    }

    [HttpDelete("{id:guid}/save")]
    public async Task<IActionResult> Unsave(Guid id)
    {
        await db.SavedItems.Where(s => s.UserId == UserId && s.TestId == id).ExecuteDeleteAsync();
        return NoContent();
    }

    /// <summary>Почати (або продовжити) проходження тесту.</summary>
    [HttpPost("{id:guid}/attempts")]
    public async Task<ActionResult<AttemptDto>> Start(Guid id)
    {
        var t = await attempts.LoadTestAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (!await CanViewAsync(t)) return Forbidden();
        if (await IsLockedAsync(t)) return PasswordRequired();

        var (attempt, error) = await attempts.StartAsync(t, UserId);
        if (error != null) return Error(error);
        return attempts.ToDto(attempt!, t);
    }

    /// <summary>Статистика тесту для автора.</summary>
    [HttpGet("{id:guid}/analytics")]
    public async Task<ActionResult<AnalyticsDto>> Analytics(Guid id)
    {
        var t = await attempts.LoadTestAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (t.AuthorId != UserId) return Forbidden();

        var done = await db.Attempts.Include(a => a.User).Include(a => a.Answers)
            .Where(a => a.TestId == id && a.Status != AttemptStatus.InProgress)
            .OrderByDescending(a => a.FinishedAt)
            .ToListAsync();

        var result = new AnalyticsDto { TestId = id, Title = t.Title, AttemptCount = done.Count };
        foreach (var a in done)
        {
            int p = TestLogic.Percent(a.Score, a.MaxScore);
            result.Distribution[Math.Min(4, p / 20)]++;
            result.Attempts.Add(new AnalyticsAttemptDto
            {
                UserName = a.User.DisplayName,
                Score = a.Score,
                MaxScore = a.MaxScore,
                Percent = p,
                FinishedAt = a.FinishedAt,
                DurationSeconds = TestLogic.DurationSeconds(a.StartedAt, a.FinishedAt)
            });
        }
        result.AveragePercent = done.Count == 0 ? 0 : (int)Math.Round(result.Attempts.Average(x => x.Percent));
        result.AverageSeconds = TestLogic.AverageSeconds(result.Attempts.Select(x => x.DurationSeconds));

        foreach (var q in t.Questions.OrderBy(q => q.Position))
        {
            var answers = done.SelectMany(a => a.Answers).Where(x => x.QuestionId == q.Id).ToList();
            int correct = answers.Count == 0 ? 0 : (int)Math.Round(100.0 * answers.Count(x => x.IsCorrect) / answers.Count);
            result.Questions.Add(new AnalyticsQuestionDto
            {
                Number = q.Position + 1,
                Text = q.Text,
                AnswersCount = answers.Count,
                CorrectPercent = correct,
                IsHard = answers.Count > 0 && correct < 50 // складне, якщо правильно відповіли менше половини
            });
        }
        return result;
    }

    /// <summary>Тест «Приватний», користувач не автор, ще не вводив правильний пароль і не отримав тест через групу.</summary>
    async Task<bool> IsLockedAsync(Test t) =>
        t.Visibility == Visibility.Password && t.PasswordHash != null && t.AuthorId != UserId
        && !await db.TestAccesses.AnyAsync(a => a.TestId == t.Id && a.UserId == UserId)
        && !await SharedWithMeAsync(t.Id);

    /// <summary>Чи може користувач відкрити тест: за видимістю або тому, що тест надано його групі.</summary>
    async Task<bool> CanViewAsync(Test t) =>
        Queries.CanView(t.AuthorId, t.Visibility, UserId) || await SharedWithMeAsync(t.Id);

    /// <summary>Тест надано (і термін ще не минув) групі, в якій бере участь користувач.</summary>
    Task<bool> SharedWithMeAsync(Guid testId) =>
        db.GroupTests.AnyAsync(gt => gt.TestId == testId
            && (gt.ExpiresAt == null || gt.ExpiresAt > DateTimeOffset.UtcNow)
            && db.GroupMembers.Any(m => m.GroupId == gt.GroupId && m.UserId == UserId));

    ObjectResult PasswordRequired() => Error("Цей тест захищено паролем.", StatusCodes.Status403Forbidden, "password_required");

    /// <summary>Новий пароль (якщо його ввели) зберігаємо ще й у зашифрованому вигляді — для показу автору.</summary>
    void KeepPasswordCopy(Test t, TestEditDto dto)
    {
        if (t.Visibility == Visibility.Password && !string.IsNullOrWhiteSpace(dto.Password))
            t.PasswordEncrypted = vault.Protect(dto.Password.Trim());
    }

    async Task<string> UniqueCodeAsync()
    {
        while (true)
        {
            var code = Queries.NewAccessCode();
            if (!await db.Tests.AnyAsync(t => t.AccessCode == code)) return code;
        }
    }
}
