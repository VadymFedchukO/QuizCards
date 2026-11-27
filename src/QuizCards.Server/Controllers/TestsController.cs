using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>Створення, редагування, перегляд тестів, аналітика та початок проходження.</summary>
[Route("api/tests")]
public class TestsController(AppDbContext db, AttemptService attempts) : ApiControllerBase
{
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<TestDetailsDto>> Get(Guid id)
    {
        var t = await db.Tests.Include(x => x.Author).Include(x => x.Questions).FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (!Queries.CanView(t.AuthorId, t.Visibility, UserId)) return Forbidden();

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
            TimeLimitMinutes = t.TimeLimitMinutes,
            MaxAttempts = t.MaxAttempts,
            AttemptsUsed = mine.Count,
            InProgressAttemptId = mine.FirstOrDefault(a => a.Status == AttemptStatus.InProgress)?.Id,
            DeckId = await db.Decks.Where(d => d.SourceTestId == id && d.AuthorId == UserId).Select(d => (Guid?)d.Id).FirstOrDefaultAsync()
        };
    }

    /// <summary>Пошук тесту за кодом доступу (для режиму «За посиланням»).</summary>
    [HttpGet("code/{code}")]
    public async Task<ActionResult<Guid>> ByCode(string code)
    {
        var t = await db.Tests.FirstOrDefaultAsync(x => x.AccessCode == code.Trim().ToUpper());
        if (t is null || !Queries.CanView(t.AuthorId, t.Visibility, UserId)) return NotFoundError("Тест з таким кодом не знайдено");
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

        var t = new Test { AuthorId = UserId, AccessCode = await UniqueCodeAsync() };
        TestLogic.Apply(t, dto);
        db.Tests.Add(t);
        await db.SaveChangesAsync();
        return t.Id;
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, TestEditDto dto)
    {
        if (TestLogic.Validate(dto) is string err) return Error(err);

        var t = await attempts.LoadTestAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (t.AuthorId != UserId) return Forbidden();

        TestLogic.Apply(t, dto);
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

    /// <summary>Копія чужого (або свого) тесту для редагування.</summary>
    [HttpPost("{id:guid}/copy")]
    public async Task<ActionResult<Guid>> Copy(Guid id)
    {
        var t = await attempts.LoadTestAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (!Queries.CanView(t.AuthorId, t.Visibility, UserId)) return Forbidden();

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

    [HttpPost("{id:guid}/save")]
    public async Task<IActionResult> Save(Guid id)
    {
        var t = await db.Tests.FindAsync(id);
        if (t is null || !Queries.CanView(t.AuthorId, t.Visibility, UserId)) return NotFoundError("Тест не знайдено");
        if (!await db.SavedItems.AnyAsync(s => s.UserId == UserId && s.TestId == id))
        {
            db.SavedItems.Add(new SavedItem { UserId = UserId, TestId = id });
            await db.SaveChangesAsync();
        }
        return NoContent();
    }

    [HttpDelete("{id:guid}/save")]
    public async Task<IActionResult> Unsave(Guid id)
    {
        await db.SavedItems.Where(s => s.UserId == UserId && s.TestId == id).ExecuteDeleteAsync();
        return NoContent();
    }

    /// <summary>Створює набір карток із запитань тесту: лицьова сторона — запитання, зворотна — правильна відповідь.</summary>
    [HttpPost("{id:guid}/deck")]
    public async Task<ActionResult<Guid>> MakeDeck(Guid id)
    {
        var t = await attempts.LoadTestAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (!Queries.CanView(t.AuthorId, t.Visibility, UserId)) return Forbidden();

        var existing = await db.Decks.FirstOrDefaultAsync(d => d.SourceTestId == id && d.AuthorId == UserId);
        if (existing != null) return existing.Id;

        var deck = new Deck
        {
            AuthorId = UserId,
            SourceTestId = id,
            Title = t.Title,
            Description = $"Створено з тесту «{t.Title}»",
            Topic = t.Topic,
            Visibility = t.AuthorId == UserId ? t.Visibility : Visibility.Private,
            Cards = t.Questions.OrderBy(q => q.Position).Select((q, i) => new Card
            {
                Position = i,
                Front = q.Text,
                Back = TestLogic.DescribeCorrect(q),
                ImageUrl = q.ImageUrl
            }).ToList()
        };
        db.Decks.Add(deck);
        await db.SaveChangesAsync();
        return deck.Id;
    }

    /// <summary>Почати (або продовжити) проходження тесту.</summary>
    [HttpPost("{id:guid}/attempts")]
    public async Task<ActionResult<AttemptDto>> Start(Guid id)
    {
        var t = await attempts.LoadTestAsync(id);
        if (t is null) return NotFoundError("Тест не знайдено");
        if (!Queries.CanView(t.AuthorId, t.Visibility, UserId)) return Forbidden();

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
                FinishedAt = a.FinishedAt
            });
        }
        result.AveragePercent = done.Count == 0 ? 0 : (int)Math.Round(result.Attempts.Average(x => x.Percent));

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

    async Task<string> UniqueCodeAsync()
    {
        while (true)
        {
            var code = Queries.NewAccessCode();
            if (!await db.Tests.AnyAsync(t => t.AccessCode == code)) return code;
        }
    }
}
