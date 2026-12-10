using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>
/// Групи: мої групи, пошук за кодом чи назвою, створення і приєднання.
/// Автор групи і учасники, яким він дозволив, надають групі свої тести.
/// </summary>
[Route("api/groups")]
public class GroupsController(AppDbContext db, TestPasswordVault vault) : ApiControllerBase
{
    const int MaxNameLength = 60;
    const int MinPasswordLength = 4;

    /// <summary>Групи, у яких користувач бере участь (спершу ті, куди приєднався нещодавно).</summary>
    [HttpGet]
    public async Task<List<GroupDto>> Mine() =>
        await db.GroupMembers
            .Where(m => m.UserId == UserId)
            .OrderByDescending(m => m.JoinedAt)
            .Join(db.Groups, m => m.GroupId, g => g.Id, (m, g) => g)
            .Select(g => new GroupDto
            {
                Id = g.Id,
                Name = g.Name,
                Code = g.Code,
                OwnerName = db.Profiles.Where(p => p.Id == g.OwnerId).Select(p => p.DisplayName).FirstOrDefault() ?? "",
                MemberCount = g.Members.Count,
                TestCount = db.GroupTests.Count(x => x.GroupId == g.Id && (x.ExpiresAt == null || x.ExpiresAt > DateTimeOffset.UtcNow)),
                IsOwner = g.OwnerId == UserId,
                IsMember = true,
                IsPrivate = g.PasswordHash != null
            })
            .ToListAsync();

    /// <summary>Пошук групи: точний збіг коду або частина назви. Приватні групи знаходяться лише за кодом.</summary>
    [HttpGet("search")]
    public async Task<ActionResult<List<GroupDto>>> Search(string q)
    {
        var text = (q ?? "").Trim();
        if (text.Length == 0) return Error("Введіть код або назву групи.");

        var code = text.ToUpper();
        var pattern = "%" + text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
        var found = await db.Groups
            .Where(g => g.Code == code || (g.PasswordHash == null && EF.Functions.ILike(g.Name, pattern)))
            .OrderByDescending(g => g.Code == code)
            .ThenByDescending(g => g.Members.Count)
            .Take(10)
            .Select(g => new
            {
                g.Id, g.Name, g.Code, g.OwnerId,
                OwnerName = db.Profiles.Where(p => p.Id == g.OwnerId).Select(p => p.DisplayName).FirstOrDefault() ?? "",
                Count = g.Members.Count,
                Tests = db.GroupTests.Count(x => x.GroupId == g.Id && (x.ExpiresAt == null || x.ExpiresAt > DateTimeOffset.UtcNow)),
                Member = g.Members.Any(m => m.UserId == UserId),
                Private = g.PasswordHash != null
            })
            .ToListAsync();

        return found.Select(g => new GroupDto
        {
            Id = g.Id,
            Name = g.Name,
            Code = g.Member ? g.Code : "",
            OwnerName = g.OwnerName,
            MemberCount = g.Count,
            TestCount = g.Tests,
            IsOwner = g.OwnerId == UserId,
            IsMember = g.Member,
            IsPrivate = g.Private
        }).ToList();
    }

    [HttpPost]
    public async Task<ActionResult<Guid>> Create(CreateGroupRequest req)
    {
        if (!RoleRules.CanCreateGroups(await db.RoleOfAsync(UserId))) return Error(RoleRules.GroupError, StatusCodes.Status403Forbidden);
        var name = (req.Name ?? "").Trim();
        if (name.Length == 0) return Error("Введіть назву групи.");
        if (name.Length > MaxNameLength) return Error($"Назва групи — до {MaxNameLength} символів.");

        var g = new Group { Name = name, OwnerId = UserId, Code = await UniqueCodeAsync() };
        if (SetPassword(g, req.Password) is ObjectResult bad) return bad;
        g.Members.Add(new GroupMember { UserId = UserId, CanShare = true });
        db.Groups.Add(g);
        await db.SaveChangesAsync();
        return g.Id;
    }

    /// <summary>Приєднатися до групи. Для приватної групи потрібен пароль.</summary>
    [HttpPost("{id:guid}/join")]
    public async Task<IActionResult> Join(Guid id, [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] JoinGroupRequest? req)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        if (!await db.GroupMembers.AnyAsync(m => m.GroupId == id && m.UserId == UserId))
        {
            if (g.PasswordHash != null)
            {
                var password = (req?.Password ?? "").Trim();
                if (password.Length == 0) return Error("Це приватна група — введіть пароль.", code: "password_required");
                if (!PasswordHasher.Verify(password, g.PasswordHash))
                {
                    await Task.Delay(500); // уповільнюємо підбір пароля
                    return Error("Неправильний пароль.", code: "wrong_password");
                }
            }
            db.GroupMembers.Add(new GroupMember { GroupId = id, UserId = UserId });
            await db.TrySaveNewAsync(); // подвійний клік: другий запит бачить, що учасник уже є
        }
        return NoContent();
    }

    /// <summary>Сторінка групи. Відкрити її можуть лише учасники.</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<GroupDetailsDto>> Get(Guid id)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        var me = await db.GroupMembers.FirstOrDefaultAsync(m => m.GroupId == id && m.UserId == UserId);
        if (me is null) return Forbidden();

        var members = await db.GroupMembers
            .Where(m => m.GroupId == id)
            .Join(db.Profiles, m => m.UserId, p => p.Id, (m, p) => new { m, p })
            .OrderByDescending(x => x.m.UserId == g.OwnerId)
            .ThenBy(x => x.m.JoinedAt)
            .Select(x => new GroupMemberDto
            {
                UserId = x.p.Id,
                Name = x.p.DisplayName,
                AvatarUrl = x.p.AvatarUrl,
                IsOwner = x.p.Id == g.OwnerId,
                CanShare = x.p.Id == g.OwnerId || x.m.CanShare
            })
            .ToListAsync();

        var now = DateTimeOffset.UtcNow;
        var shared = await db.GroupTests
            .Where(x => x.GroupId == id && (x.ExpiresAt == null || x.ExpiresAt > now))
            .OrderByDescending(x => x.AddedAt)
            .Select(x => new
            {
                x.TestId,
                x.AddedById,
                x.AddedAt,
                x.ExpiresAt,
                AddedBy = db.Profiles.Where(p => p.Id == x.AddedById).Select(p => p.DisplayName).FirstOrDefault() ?? ""
            })
            .ToListAsync();
        var ids = shared.Select(x => x.TestId).ToList();
        var summaries = await db.Tests.Where(t => ids.Contains(t.Id)).ToSummaries(db, UserId).ToDictionaryAsync(t => t.Id);

        var sharedDecks = await db.GroupDecks
            .Where(x => x.GroupId == id)
            .OrderByDescending(x => x.AddedAt)
            .Select(x => new
            {
                x.DeckId,
                x.AddedById,
                x.AddedAt,
                AddedBy = db.Profiles.Where(p => p.Id == x.AddedById).Select(p => p.DisplayName).FirstOrDefault() ?? ""
            })
            .ToListAsync();
        var deckIds = sharedDecks.Select(x => x.DeckId).ToList();
        var deckSummaries = await db.Decks.Where(d => deckIds.Contains(d.Id)).ToSummaries(db, UserId).ToDictionaryAsync(d => d.Id);

        bool isOwner = g.OwnerId == UserId;
        return new GroupDetailsDto
        {
            Id = g.Id,
            Name = g.Name,
            Code = g.Code,
            OwnerName = members.FirstOrDefault(m => m.IsOwner)?.Name ?? "",
            IsOwner = isOwner,
            CanShare = isOwner || me.CanShare,
            IsPrivate = g.PasswordHash != null,
            Password = isOwner ? vault.TryUnprotect(g.PasswordEncrypted) : null,
            Members = members,
            Tests = shared.Where(x => summaries.ContainsKey(x.TestId)).Select(x => new GroupTestDto
            {
                Test = summaries[x.TestId],
                AddedByName = x.AddedBy,
                AddedAt = x.AddedAt,
                ExpiresAt = x.ExpiresAt,
                CanRemove = isOwner || x.AddedById == UserId
            }).ToList(),
            Decks = sharedDecks.Where(x => deckSummaries.ContainsKey(x.DeckId)).Select(x => new GroupDeckDto
            {
                Deck = deckSummaries[x.DeckId],
                AddedByName = x.AddedBy,
                AddedAt = x.AddedAt,
                CanRemove = isOwner || x.AddedById == UserId
            }).ToList()
        };
    }

    /// <summary>Надати групі свій тест — тимчасово (до ExpiresAt) або доки існує група. Може автор групи або учасник з дозволом.</summary>
    [HttpPost("{id:guid}/tests")]
    public async Task<IActionResult> AddTest(Guid id, AddGroupTestRequest req)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        var me = await db.GroupMembers.FirstOrDefaultAsync(m => m.GroupId == id && m.UserId == UserId);
        if (me is null || (g.OwnerId != UserId && !me.CanShare)) return Error("Автор групи не дозволив вам додавати тести.", StatusCodes.Status403Forbidden);

        var test = await db.Tests.FirstOrDefaultAsync(t => t.Id == req.TestId);
        if (test is null) return NotFoundError("Тест не знайдено");
        if (test.AuthorId != UserId) return Error("Додавати можна лише власні тести.", StatusCodes.Status403Forbidden);

        var now = DateTimeOffset.UtcNow;
        var expiresAt = req.ExpiresAt?.ToUniversalTime();   // PostgreSQL приймає лише UTC
        if (expiresAt <= now.AddMinutes(1)) return Error("Термін доступу має бути в майбутньому.");

        // Тимчасово наданий тест, термін якого минув, можна надати знову — запис оновлюється.
        var gt = await db.GroupTests.FirstOrDefaultAsync(x => x.GroupId == id && x.TestId == req.TestId);
        if (gt is null)
            db.GroupTests.Add(new GroupTest { GroupId = id, TestId = req.TestId, AddedById = UserId, ExpiresAt = expiresAt });
        else if (gt.ExpiresAt is DateTimeOffset old && old <= now)
        {
            gt.AddedById = UserId;
            gt.ExpiresAt = expiresAt;   // AddedAt не змінюємо: історія охоплює й попередній період
        }
        else return NoContent();

        await db.TrySaveNewAsync(); // той самий тест паралельно вже надали — результат однаковий
        return NoContent();
    }

    /// <summary>
    /// Прибрати тест з групи: автор групи або той, хто його додав.
    /// Запис не видаляємо, а закриваємо доступ — щоб у групі лишилася історія проходжень.
    /// </summary>
    [HttpDelete("{id:guid}/tests/{testId:guid}")]
    public async Task<IActionResult> RemoveTest(Guid id, Guid testId)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        var gt = await db.GroupTests.FirstOrDefaultAsync(x => x.GroupId == id && x.TestId == testId);
        var now = DateTimeOffset.UtcNow;
        if (gt is null || gt.ExpiresAt <= now) return NoContent();
        if (g.OwnerId != UserId && gt.AddedById != UserId) return Forbidden();

        gt.ExpiresAt = now;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Надати групі свій набір флешкарток. Може автор групи або учасник з дозволом.</summary>
    [HttpPost("{id:guid}/decks")]
    public async Task<IActionResult> AddDeck(Guid id, AddGroupDeckRequest req)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        var me = await db.GroupMembers.FirstOrDefaultAsync(m => m.GroupId == id && m.UserId == UserId);
        if (me is null || (g.OwnerId != UserId && !me.CanShare)) return Error("Автор групи не дозволив вам додавати матеріали.", StatusCodes.Status403Forbidden);

        var deck = await db.Decks.FirstOrDefaultAsync(d => d.Id == req.DeckId);
        if (deck is null) return NotFoundError("Набір не знайдено");
        if (deck.AuthorId != UserId) return Error("Додавати можна лише власні набори.", StatusCodes.Status403Forbidden);

        if (!await db.GroupDecks.AnyAsync(x => x.GroupId == id && x.DeckId == req.DeckId))
        {
            db.GroupDecks.Add(new GroupDeck { GroupId = id, DeckId = req.DeckId, AddedById = UserId });
            await db.TrySaveNewAsync();
        }
        return NoContent();
    }

    /// <summary>Прибрати набір з групи: автор групи або той, хто його додав. Прогрес вивчення учасників лишається.</summary>
    [HttpDelete("{id:guid}/decks/{deckId:guid}")]
    public async Task<IActionResult> RemoveDeck(Guid id, Guid deckId)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        var gd = await db.GroupDecks.FirstOrDefaultAsync(x => x.GroupId == id && x.DeckId == deckId);
        if (gd is null) return NoContent();
        if (g.OwnerId != UserId && gd.AddedById != UserId) return Forbidden();

        db.GroupDecks.Remove(gd);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>
    /// Історія проходжень тестів групи — і чинних, і тих, чий термін минув чи які прибрали.
    /// Враховуються завершені спроби теперішніх учасників за час, поки тест був наданий групі.
    /// Автор групи й той, хто надав тест, бачать спроби всіх; інші учасники — лише свої.
    /// </summary>
    [HttpGet("{id:guid}/history")]
    public async Task<ActionResult<GroupHistoryDto>> History(Guid id)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        if (!await db.GroupMembers.AnyAsync(m => m.GroupId == id && m.UserId == UserId)) return Forbidden();

        var now = DateTimeOffset.UtcNow;
        var shared = await db.GroupTests
            .Where(x => x.GroupId == id)
            .OrderByDescending(x => x.AddedAt)
            .Select(x => new
            {
                x.TestId, x.Test.Title, x.AddedById, x.AddedAt, x.ExpiresAt,
                AddedBy = db.Profiles.Where(p => p.Id == x.AddedById).Select(p => p.DisplayName).FirstOrDefault() ?? ""
            })
            .ToListAsync();

        var ids = shared.Select(x => x.TestId).ToList();
        var attempts = await db.Attempts
            .Where(a => ids.Contains(a.TestId) && a.Status != AttemptStatus.InProgress
                        && db.GroupMembers.Any(m => m.GroupId == id && m.UserId == a.UserId))
            .Select(a => new { a.TestId, a.UserId, UserName = a.User.DisplayName, a.Score, a.MaxScore, a.StartedAt, a.FinishedAt })
            .ToListAsync();

        var result = new GroupHistoryDto();
        foreach (var x in shared)
        {
            bool seesAll = g.OwnerId == UserId || x.AddedById == UserId;
            var inWindow = attempts
                .Where(a => a.TestId == x.TestId && a.StartedAt >= x.AddedAt && (x.ExpiresAt == null || a.StartedAt <= x.ExpiresAt))
                .Where(a => seesAll || a.UserId == UserId)
                .OrderByDescending(a => a.FinishedAt)
                .Select(a => new { a.UserId, Dto = new AnalyticsAttemptDto
                {
                    UserName = a.UserName,
                    Score = a.Score,
                    MaxScore = a.MaxScore,
                    Percent = TestLogic.Percent(a.Score, a.MaxScore),
                    FinishedAt = a.FinishedAt,
                    DurationSeconds = TestLogic.DurationSeconds(a.StartedAt, a.FinishedAt)
                } })
                .ToList();

            result.Tests.Add(new GroupHistoryTestDto
            {
                TestId = x.TestId,
                Title = x.Title,
                AddedByName = x.AddedBy,
                AddedAt = x.AddedAt,
                ExpiresAt = x.ExpiresAt,
                IsActive = x.ExpiresAt == null || x.ExpiresAt > now,
                SeesAll = seesAll,
                AttemptCount = inWindow.Count,
                ParticipantCount = inWindow.Select(a => a.UserId).Distinct().Count(),
                AveragePercent = inWindow.Count == 0 ? 0 : (int)Math.Round(inWindow.Average(a => a.Dto.Percent)),
                BestPercent = inWindow.Count == 0 ? 0 : inWindow.Max(a => a.Dto.Percent),
                AverageSeconds = TestLogic.AverageSeconds(inWindow.Select(a => a.Dto.DurationSeconds)),
                Attempts = inWindow.Select(a => a.Dto).ToList()
            });
        }
        return result;
    }

    /// <summary>Автор групи дозволяє або забороняє учаснику додавати тести.</summary>
    [HttpPut("{id:guid}/members/{userId:guid}/share")]
    public async Task<IActionResult> SetCanShare(Guid id, Guid userId, SetCanShareRequest req)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        if (g.OwnerId != UserId) return Forbidden();
        if (userId == g.OwnerId) return Error("Автор групи завжди може додавати тести.");

        var m = await db.GroupMembers.FirstOrDefaultAsync(x => x.GroupId == id && x.UserId == userId);
        if (m is null) return NotFoundError("Учасника не знайдено");
        m.CanShare = req.CanShare;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Вийти з групи. Тести й набори, які учасник додав, зникають з групи (історія проходжень лишається).</summary>
    [HttpPost("{id:guid}/leave")]
    public async Task<IActionResult> Leave(Guid id)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        if (g.OwnerId == UserId) return Error("Автор не може вийти з групи — її можна лише видалити.");

        var now = DateTimeOffset.UtcNow;
        await db.GroupTests
            .Where(x => x.GroupId == id && x.AddedById == UserId && (x.ExpiresAt == null || x.ExpiresAt > now))
            .ExecuteUpdateAsync(x => x.SetProperty(gt => gt.ExpiresAt, now));
        await db.GroupDecks.Where(x => x.GroupId == id && x.AddedById == UserId).ExecuteDeleteAsync();
        await db.GroupMembers.Where(m => m.GroupId == id && m.UserId == UserId).ExecuteDeleteAsync();
        return NoContent();
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NoContent();
        if (g.OwnerId != UserId) return Forbidden();
        db.Groups.Remove(g);
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Автор групи задає новий пароль (група стає приватною) або прибирає його (група стає відкритою).</summary>
    [HttpPut("{id:guid}/password")]
    public async Task<IActionResult> ChangePassword(Guid id, SetGroupPasswordRequest req)
    {
        var g = await db.Groups.FirstOrDefaultAsync(x => x.Id == id);
        if (g is null) return NotFoundError("Групу не знайдено");
        if (g.OwnerId != UserId) return Forbidden();
        if (SetPassword(g, req.Password) is ObjectResult bad) return bad;
        await db.SaveChangesAsync();
        return NoContent();
    }

    /// <summary>Порожній пароль робить групу відкритою. Повертає помилку, якщо пароль закороткий.</summary>
    ObjectResult? SetPassword(Group g, string? raw)
    {
        var password = (raw ?? "").Trim();
        if (password.Length == 0)
        {
            g.PasswordHash = null;
            g.PasswordEncrypted = null;
            return null;
        }
        if (password.Length < MinPasswordLength) return Error($"Пароль має містити щонайменше {MinPasswordLength} символи.");
        g.PasswordHash = PasswordHasher.Hash(password);
        g.PasswordEncrypted = vault.Protect(password);
        return null;
    }

    async Task<string> UniqueCodeAsync()
    {
        while (true)
        {
            var code = Queries.NewAccessCode();
            if (!await db.Groups.AnyAsync(g => g.Code == code)) return code;
        }
    }
}
