using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>Головна сторінка, бібліотека, пошук і завантаження зображень.</summary>
[Route("api")]
public class HomeController(AppDbContext db, StorageService storage, OnlineTracker online) : ApiControllerBase
{
    [HttpGet("home")]
    public async Task<HomeDto> Home()
    {
        var now = DateTimeOffset.UtcNow;
        return new HomeDto
        {
            DisplayName = await db.Profiles.Where(p => p.Id == UserId).Select(p => p.DisplayName).FirstOrDefaultAsync() ?? "",
            DueCards = await db.CardProgress.CountAsync(p => p.UserId == UserId && p.DueAt <= now),
            PublicTests = await db.Tests.CountAsync(t => t.Visibility == Visibility.Public),
            PublicDecks = await db.Decks.CountAsync(d => d.Visibility == Visibility.Public),
            PublicCards = await db.Decks.Where(d => d.Visibility == Visibility.Public).SumAsync(d => d.Cards.Count),
            OnlineUsers = online.Count()
        };
    }

    /// <summary>Історія користувача: пройдені тести та вивчені набори карток.</summary>
    /// <param name="kind">all, tests або decks.</param>
    /// <param name="days">0 — за весь час, інакше лише за останні N днів.</param>
    /// <param name="sort">new (спершу нові) або old.</param>
    /// <param name="q">Код тесту або частина назви.</param>
    /// <param name="status">all, done (завершені) або unfinished (розпочаті, але не завершені тести).</param>
    [HttpGet("history")]
    public async Task<List<HistoryItemDto>> History(string kind = "all", int days = 0, string sort = "new", string? q = null, string status = "all")
    {
        // Незавершеними бувають лише тести, тож для «unfinished» набори карток не показуємо.
        if (status == "unfinished" && kind == "decks") return [];
        DateTimeOffset? since = days > 0 ? DateTimeOffset.UtcNow.AddDays(-days) : null;
        string text = (q ?? "").Trim();
        string pattern = $"%{text}%";
        var items = new List<HistoryItemDto>();

        if (kind is "all" or "tests")
        {
            var attempts = db.Attempts.Where(a => a.UserId == UserId && a.Status != AttemptStatus.InProgress && a.FinishedAt != null);
            if (since != null) attempts = attempts.Where(a => a.FinishedAt >= since);
            if (text.Length > 0)
                attempts = attempts.Where(a => a.Test.AccessCode.ToUpper() == text.ToUpper() || EF.Functions.ILike(a.Test.Title, pattern));
            attempts = sort == "old" ? attempts.OrderBy(a => a.FinishedAt) : attempts.OrderByDescending(a => a.FinishedAt);

            if (status != "unfinished")
                items.AddRange(await attempts.Take(50).Select(a => new HistoryItemDto
                {
                    Kind = "test",
                    ItemId = a.TestId,
                    Title = a.Test.Title,
                    AttemptId = a.Id,
                    Score = a.Score,
                    MaxScore = a.MaxScore,
                    Percent = a.MaxScore == 0 ? 0 : (int)Math.Round(a.Score / a.MaxScore * 100),
                    Date = a.FinishedAt!.Value
                }).ToListAsync());

            if (status != "done")
            {
                // Розпочаті спроби, у яких ще не вийшов час.
                var expiredBefore = DateTimeOffset.UtcNow - AttemptService.Grace;
                var open = db.Attempts.Where(a => a.UserId == UserId && a.Status == AttemptStatus.InProgress
                                                  && (a.Deadline == null || a.Deadline > expiredBefore));
                if (since != null) open = open.Where(a => a.StartedAt >= since);
                if (text.Length > 0)
                    open = open.Where(a => a.Test.AccessCode.ToUpper() == text.ToUpper() || EF.Functions.ILike(a.Test.Title, pattern));

                items.AddRange(await open.OrderByDescending(a => a.StartedAt).Take(50).Select(a => new HistoryItemDto
                {
                    Kind = "test",
                    ItemId = a.TestId,
                    Title = a.Test.Title,
                    AttemptId = a.Id,
                    Unfinished = true,
                    AnsweredCount = a.Answers.Count,
                    QuestionCount = a.Test.Questions.Count,
                    Date = a.StartedAt
                }).ToListAsync());
            }
        }

        if ((kind is "all" or "decks") && status != "unfinished")
        {
            // Один запис на набір: коли востаннє повторювали і скільки карток.
            var reviews = db.CardProgress.Where(p => p.UserId == UserId && p.LastReviewedAt != null);
            if (since != null) reviews = reviews.Where(p => p.LastReviewedAt >= since);

            var decks = from p in reviews
                        join d in db.Decks on p.Card.DeckId equals d.Id
                        group p by new { d.Id, d.Title } into g
                        select new HistoryItemDto
                        {
                            Kind = "deck",
                            ItemId = g.Key.Id,
                            Title = g.Key.Title,
                            CardsReviewed = g.Count(),
                            Date = g.Max(p => p.LastReviewedAt)!.Value
                        };
            if (text.Length > 0) decks = decks.Where(d => EF.Functions.ILike(d.Title, pattern));
            decks = sort == "old" ? decks.OrderBy(d => d.Date) : decks.OrderByDescending(d => d.Date);
            items.AddRange(await decks.Take(50).ToListAsync());
        }

        var ordered = sort == "old" ? items.OrderBy(i => i.Date) : items.OrderByDescending(i => i.Date);
        return ordered.Take(50).ToList();
    }

    /// <summary>Сигнал «я на сайті»: відкрита вкладка надсилає його раз на хвилину. Повертає кількість онлайн.</summary>
    [HttpPost("presence")]
    public int Presence() => online.Count(); // сам запит уже оновив час (див. Program.cs)

    [HttpGet("library")]
    public async Task<LibraryDto> Library() => new()
    {
        MyTests = await db.Tests.Where(t => t.AuthorId == UserId).OrderByDescending(t => t.UpdatedAt)
            .ToSummaries(db, UserId).ToListAsync(),
        SavedTests = await db.Tests.Where(t => db.SavedItems.Any(s => s.UserId == UserId && s.TestId == t.Id) && t.Visibility != Visibility.Private)
            .ToSummaries(db, UserId).ToListAsync(),
        MyDecks = await db.Decks.Where(d => d.AuthorId == UserId).OrderByDescending(d => d.CreatedAt)
            .ToSummaries(db, UserId).ToListAsync(),
        SavedDecks = await db.Decks.Where(d => db.SavedItems.Any(s => s.UserId == UserId && s.DeckId == d.Id) && d.Visibility != Visibility.Private)
            .ToSummaries(db, UserId).ToListAsync()
    };

    /// <summary>
    /// Блок «Може вас зацікавити» на головній (сітка 5×4): випадкові публічні тести й набори карток усіх тем упереміш.
    /// Під кожною карткою клієнт підписує її тему.
    /// </summary>
    [HttpGet("discover")]
    public async Task<DiscoverDto> Discover()
    {
        const int count = 20;
        var tests = db.Tests.Where(t => t.Visibility == Visibility.Public && t.Questions.Count > 0);
        var decks = db.Decks.Where(d => d.Visibility == Visibility.Public && d.Cards.Count > 0);

        // Беремо до count з кожного виду, перемішуємо і лишаємо count — так ряд повний,
        // навіть якщо наборів (чи тестів) мало.
        var recTests = await tests.OrderBy(_ => EF.Functions.Random()).Take(count).ToSummaries(db, UserId).ToListAsync();
        var recDecks = await decks.OrderBy(_ => EF.Functions.Random()).Take(count).ToSummaries(db, UserId).ToListAsync();
        var items = recTests.Select(t => new DiscoverItemDto { Test = t })
            .Concat(recDecks.Select(d => new DiscoverItemDto { Deck = d }))
            .OrderBy(_ => Random.Shared.Next())
            .Take(count)
            .ToList();

        return new DiscoverDto { Items = items };
    }

    /// <summary>Пошук публічних матеріалів за назвою або темою.</summary>
    /// <param name="q">Текст пошуку.</param>
    /// <param name="kind">all, tests або decks.</param>
    /// <param name="minQuestions">Мінімальна кількість запитань / карток.</param>
    /// <param name="sort">new (спершу нові) або old.</param>
    /// <param name="topic">Тема тесту або набору карток.</param>
    [HttpGet("search")]
    public async Task<SearchResultDto> Search(string? q, string kind = "all", int minQuestions = 0, string sort = "new", string? topic = null)
    {
        var words = SearchPatterns(q);
        string topicPattern = $"%{(topic ?? "").Trim()}%";
        var result = new SearchResultDto();

        if (kind is "all" or "tests")
        {
            var tests = db.Tests.Where(t => t.Visibility == Visibility.Public && t.Questions.Count >= minQuestions)
                .Where(t => EF.Functions.ILike(t.Topic ?? "", topicPattern));
            // Кожне слово запиту має знайтися в назві, темі (категорії) або описі.
            foreach (var p in words)
                tests = tests.Where(t => EF.Functions.ILike(t.Title, p) || EF.Functions.ILike(t.Topic ?? "", p)
                                         || EF.Functions.ILike(t.Description ?? "", p));
            tests = sort == "old" ? tests.OrderBy(t => t.CreatedAt) : tests.OrderByDescending(t => t.CreatedAt);
            result.Tests = await tests.Take(50).ToSummaries(db, UserId).ToListAsync();
        }

        if (kind is "all" or "decks")
        {
            var decks = db.Decks.Where(d => d.Visibility == Visibility.Public && d.Cards.Count >= minQuestions)
                .Where(d => EF.Functions.ILike(d.Topic ?? "", topicPattern));
            foreach (var p in words)
                decks = decks.Where(d => EF.Functions.ILike(d.Title, p) || EF.Functions.ILike(d.Topic ?? "", p)
                                         || EF.Functions.ILike(d.Description ?? "", p));
            decks = sort == "old" ? decks.OrderBy(d => d.CreatedAt) : decks.OrderByDescending(d => d.CreatedAt);
            result.Decks = await decks.Take(50).ToSummaries(db, UserId).ToListAsync();
        }
        return result;
    }

    /// <summary>
    /// Розбиває запит на слова й робить з них ILIKE-шаблони. У довших слів відкидається закінчення,
    /// щоб «історії», «історію» знаходили тему «Історія», а «математики» — «Математика».
    /// </summary>
    static List<string> SearchPatterns(string? q)
    {
        var separators = new[] { ' ', ',', '.', ';', ':', '-', '/', '\t' };
        return (q ?? "").Split(separators, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Replace("\\", "").Replace("%", "").Replace("_", ""))
            .Where(w => w.Length > 0)
            .Select(w => w.Length >= 6 ? w[..^2] : w.Length >= 4 ? w[..^1] : w)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .Select(w => $"%{w}%")
            .ToList();
    }

    /// <summary>Завантаження зображення (до 5 МБ) у Supabase Storage.</summary>
    [HttpPost("images")]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<ActionResult<UploadResult>> Upload(IFormFile file)
    {
        var allowed = new Dictionary<string, string>
        {
            ["image/png"] = ".png",
            ["image/jpeg"] = ".jpg",
            ["image/webp"] = ".webp",
            ["image/gif"] = ".gif"
        };
        if (file is null || file.Length == 0) return Error("Файл порожній.");
        if (!allowed.TryGetValue(file.ContentType, out var ext)) return Error("Підтримуються лише PNG, JPG, WEBP і GIF.");

        await using var stream = file.OpenReadStream();
        var url = await storage.UploadAsync(stream, file.ContentType, ext);
        return new UploadResult(url);
    }
}
