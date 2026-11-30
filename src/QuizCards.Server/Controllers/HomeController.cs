using Microsoft.AspNetCore.Mvc;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>Головна сторінка, бібліотека, пошук і завантаження зображень.</summary>
[Route("api")]
public class HomeController(AppDbContext db, StorageService storage) : ApiControllerBase
{
    [HttpGet("home")]
    public async Task<HomeDto> Home()
    {
        return new HomeDto
        {
            DisplayName = await db.Profiles.Where(p => p.Id == UserId).Select(p => p.DisplayName).FirstOrDefaultAsync() ?? "",
            PublicTests = await db.Tests.CountAsync(t => t.Visibility == Visibility.Public),
            PublicCards = await db.Decks.Where(d => d.Visibility == Visibility.Public).SumAsync(d => d.Cards.Count),
            // Одна людина = один рахунок, навіть якщо вона входила різними способами (пароль, Google) і має кілька профілів.
            UsersToday = await db.Profiles
                .Where(p => p.LastSeenAt >= ActivityTracker.StartOfToday())
                .Select(p => p.Email.ToLower())
                .Distinct()
                .CountAsync()
        };
    }

    /// <summary>Історія користувача: пройдені тести та вивчені набори карток.</summary>
    /// <param name="kind">all, tests або decks.</param>
    /// <param name="days">0 — за весь час, інакше лише за останні N днів.</param>
    /// <param name="sort">new (спершу нові) або old.</param>
    /// <param name="q">Частина назви чи теми, код тесту або дата (27.11.2026, 27.11).</param>
    /// <param name="status">all, done (завершені) або unfinished (розпочаті, але не завершені тести).</param>
    /// <param name="tz">Зсув часового поясу користувача від UTC у хвилинах — щоб дата в пошуку означала його добу.</param>
    [HttpGet("history")]
    public async Task<List<HistoryItemDto>> History(string kind = "all", int days = 0, string sort = "new", string? q = null, string status = "all", int tz = 0)
    {
        // Незавершеними бувають лише тести, тож для «unfinished» набори карток не показуємо.
        if (status == "unfinished" && kind == "decks") return [];
        DateTimeOffset? since = days > 0 ? DateTimeOffset.UtcNow.AddDays(-days) : null;
        string text = (q ?? "").Trim();
        // Запит має збігатися з початком назви чи теми або з початком будь-якого слова в них:
        // «ка» знаходить «Каток», але не «Математика» чи «перевірка».
        string pattern = WordStartPattern(text);
        // Якщо запит — дата, шукаємо записи за цю добу, а не за назвою.
        var day = ParseDay(text, tz);
        var items = new List<HistoryItemDto>();

        if (kind is "all" or "tests")
        {
            var attempts = db.Attempts.Where(a => a.UserId == UserId && a.Status != AttemptStatus.InProgress && a.FinishedAt != null && a.ArchivedAt == null);
            if (since != null) attempts = attempts.Where(a => a.FinishedAt >= since);
            if (day is { } d1)
                attempts = attempts.Where(a => a.FinishedAt >= d1.From && a.FinishedAt < d1.To);
            else if (text.Length > 0)
                attempts = attempts.Where(a => a.Test.AccessCode.ToUpper() == text.ToUpper() || Regex.IsMatch(a.Test.Title, pattern, RegexOptions.IgnoreCase)
                                               || Regex.IsMatch(a.Test.Topic ?? "", pattern, RegexOptions.IgnoreCase));
            attempts = sort == "old" ? attempts.OrderBy(a => a.FinishedAt) : attempts.OrderByDescending(a => a.FinishedAt);

            if (status != "unfinished")
                items.AddRange(await attempts.Take(50).Select(a => new HistoryItemDto
                {
                    Kind = "test",
                    ItemId = a.TestId,
                    Title = a.Test.Title,
                    Topic = a.Test.Topic,
                    AttemptId = a.Id,
                    Score = a.Score,
                    MaxScore = a.MaxScore,
                    Percent = a.MaxScore == 0 ? 0 : (int)Math.Round(a.Score / a.MaxScore * 100),
                    CorrectCount = a.Answers.Count(x => x.IsCorrect),
                    QuestionCount = a.Test.Questions.Count,
                    StartedAt = a.StartedAt,
                    Date = a.FinishedAt!.Value
                }).ToListAsync());

            if (status != "done")
            {
                // Розпочаті спроби, у яких ще не вийшов час.
                var expiredBefore = DateTimeOffset.UtcNow - AttemptService.Grace;
                var open = db.Attempts.Where(a => a.UserId == UserId && a.Status == AttemptStatus.InProgress
                                                  && (a.Deadline == null || a.Deadline > expiredBefore));
                if (since != null) open = open.Where(a => a.StartedAt >= since);
                if (day is { } d2)
                    open = open.Where(a => a.StartedAt >= d2.From && a.StartedAt < d2.To);
                else if (text.Length > 0)
                    open = open.Where(a => a.Test.AccessCode.ToUpper() == text.ToUpper() || Regex.IsMatch(a.Test.Title, pattern, RegexOptions.IgnoreCase)
                                           || Regex.IsMatch(a.Test.Topic ?? "", pattern, RegexOptions.IgnoreCase));

                items.AddRange(await open.OrderByDescending(a => a.StartedAt).Take(50).Select(a => new HistoryItemDto
                {
                    Kind = "test",
                    ItemId = a.TestId,
                    Title = a.Test.Title,
                    Topic = a.Test.Topic,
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
                        group p by new { d.Id, d.Title, d.Topic } into g
                        select new HistoryItemDto
                        {
                            Kind = "deck",
                            ItemId = g.Key.Id,
                            Title = g.Key.Title,
                            Topic = g.Key.Topic,
                            CardsReviewed = g.Count(),
                            Date = g.Max(p => p.LastReviewedAt)!.Value
                        };
            if (day is { } d3) decks = decks.Where(d => d.Date >= d3.From && d.Date < d3.To);
            else if (text.Length > 0) decks = decks.Where(d => Regex.IsMatch(d.Title, pattern, RegexOptions.IgnoreCase) || Regex.IsMatch(d.Topic ?? "", pattern, RegexOptions.IgnoreCase));
            decks = sort == "old" ? decks.OrderBy(d => d.Date) : decks.OrderByDescending(d => d.Date);
            items.AddRange(await decks.Take(50).ToListAsync());
        }

        var ordered = sort == "old" ? items.OrderBy(i => i.Date) : items.OrderByDescending(i => i.Date);
        return ordered.Take(50).ToList();
    }

    /// <summary>
    /// Регулярний вираз PostgreSQL: текст на початку рядка або одразу після пробілу, дужки, лапок чи розділового знака.
    /// Роздільники перелічені явно, бо класи на кшталт [[:alnum:]] залежать від локалі БД і можуть не знати кирилиці.
    /// </summary>
    static string WordStartPattern(string text)
    {
        var escaped = new System.Text.StringBuilder();
        foreach (var c in text)
        {
            if (@"\^$.|?*+()[]{}".Contains(c)) escaped.Append('\\');
            escaped.Append(c);
        }
        return @"(^|[\s(\[{«»""'„“”‘’`\-–—,.:;/!?])" + escaped;
    }

    /// <summary>
    /// Розпізнає дату в запиті історії: 27.11.2026, 27.11.26, 27.11 (поточний рік), також через «/» чи «-».
    /// Повертає межі доби користувача в UTC або null, якщо це не дата.
    /// </summary>
    static (DateTimeOffset From, DateTimeOffset To)? ParseDay(string text, int tzMinutes)
    {
        if (text.Length == 0) return null;
        var normalized = text.Replace('/', '.').Replace('-', '.');
        var offset = TimeSpan.FromMinutes(Math.Clamp(tzMinutes, -14 * 60, 14 * 60));
        string[] formats = ["d.M.yyyy", "d.M.yy", "d.M"];
        if (!DateTime.TryParseExact(normalized, formats, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out var date)) return null;
        if (!normalized.Count(c => c == '.').Equals(2))
            date = new DateTime(DateTimeOffset.UtcNow.ToOffset(offset).Year, date.Month, date.Day);
        var from = new DateTimeOffset(date.Date, offset).ToUniversalTime();
        return (from, from.AddDays(1));
    }

    [HttpGet("library")]
    public async Task<LibraryDto> Library() => new()
    {
        MyTests = await db.Tests.Where(t => t.AuthorId == UserId).OrderByDescending(t => t.UpdatedAt)
            .ToSummaries(db, UserId).ToListAsync(),
        SavedTests = await db.Tests.Where(t => db.SavedItems.Any(s => s.UserId == UserId && s.TestId == t.Id) && t.Visibility != Visibility.Private)
            .ToSummaries(db, UserId).ToListAsync(),
        MyDecks = await db.Decks.Where(d => d.AuthorId == UserId).OrderByDescending(d => d.CreatedAt)
            .ToSummaries(db, UserId).ToListAsync()
    };

    /// <summary>
    /// Блок «Може вас зацікавити» на головній: випадкові публічні тести й набори карток усіх тем упереміш.
    /// Клієнт показує їх сторінками по 20 (сітка 5×4) з нумерацією 1, 2, 3… під сіткою
    /// і підписує під кожною карткою її тему.
    /// </summary>
    [HttpGet("discover")]
    public async Task<DiscoverDto> Discover()
    {
        const int count = 100; // до 5 сторінок по 20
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
    /// <param name="saved">Лише вподобані поточним користувачем.</param>
    [HttpGet("search")]
    public async Task<SearchResultDto> Search(string? q, string kind = "all", int minQuestions = 0, string sort = "new", string? topic = null, bool saved = false)
    {
        var words = SearchPatterns(q);
        string topicPattern = $"%{(topic ?? "").Trim()}%";
        string rawQuery = (q ?? "").Trim().Replace("\\", "").Replace("%", "").Replace("_", "");
        string? prefix = rawQuery.Length > 0 ? rawQuery + "%" : null;
        var result = new SearchResultDto();

        if (kind is "all" or "tests")
        {
            var tests = db.Tests.Where(t => t.Visibility == Visibility.Public && t.Questions.Count >= minQuestions)
                .Where(t => EF.Functions.ILike(t.Topic ?? "", topicPattern));
            if (saved) tests = tests.Where(t => db.SavedItems.Any(s => s.UserId == UserId && s.TestId == t.Id));
            // Кожне слово запиту має знайтися в назві, темі (категорії) або описі.
            foreach (var p in words)
                tests = tests.Where(t => EF.Functions.ILike(t.Title, p) || EF.Functions.ILike(t.Topic ?? "", p)
                                         || EF.Functions.ILike(t.Description ?? "", p));
            // Спершу ті, чия назва починається із запиту (щоб вони не випали за ліміт 50), далі — за датою.
            var ranked = tests.OrderByDescending(t => prefix != null && EF.Functions.ILike(t.Title, prefix));
            tests = sort == "old" ? ranked.ThenBy(t => t.CreatedAt) : ranked.ThenByDescending(t => t.CreatedAt);
            result.Tests = await tests.Take(50).ToSummaries(db, UserId).ToListAsync();
        }

        if (kind is "all" or "decks")
        {
            var decks = db.Decks.Where(d => d.Visibility == Visibility.Public && d.Cards.Count >= minQuestions)
                .Where(d => EF.Functions.ILike(d.Topic ?? "", topicPattern));
            if (saved) decks = decks.Where(d => db.SavedItems.Any(s => s.UserId == UserId && s.DeckId == d.Id));
            foreach (var p in words)
                decks = decks.Where(d => EF.Functions.ILike(d.Title, p) || EF.Functions.ILike(d.Topic ?? "", p)
                                         || EF.Functions.ILike(d.Description ?? "", p));
            var ranked = decks.OrderByDescending(d => prefix != null && EF.Functions.ILike(d.Title, prefix));
            decks = sort == "old" ? ranked.ThenBy(d => d.CreatedAt) : ranked.ThenByDescending(d => d.CreatedAt);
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
