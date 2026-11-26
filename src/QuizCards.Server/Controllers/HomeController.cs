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
            OnlineUsers = online.Count(),
            RecentTests = await db.Tests.Where(t => t.AuthorId == UserId).OrderByDescending(t => t.UpdatedAt)
                .Take(4).ToSummaries(db, UserId).ToListAsync(),
            RecentDecks = await db.Decks.Where(d => d.AuthorId == UserId).OrderByDescending(d => d.CreatedAt)
                .Take(4).ToSummaries(db, UserId).ToListAsync(),
            RecentAttempts = await db.Attempts.Where(a => a.UserId == UserId && a.Status != AttemptStatus.InProgress)
                .OrderByDescending(a => a.FinishedAt).Take(5)
                .Select(a => new AttemptHistoryDto
                {
                    AttemptId = a.Id,
                    TestId = a.TestId,
                    TestTitle = a.Test.Title,
                    Score = a.Score,
                    MaxScore = a.MaxScore,
                    Percent = a.MaxScore == 0 ? 0 : (int)Math.Round(a.Score / a.MaxScore * 100),
                    FinishedAt = a.FinishedAt
                }).ToListAsync()
        };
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

    /// <summary>Пошук публічних матеріалів за назвою або темою.</summary>
    /// <param name="q">Текст пошуку.</param>
    /// <param name="kind">all, tests або decks.</param>
    /// <param name="minQuestions">Мінімальна кількість запитань / карток.</param>
    /// <param name="sort">new (спершу нові) або old.</param>
    /// <param name="topic">Тема (для наборів карток — шукається в назві та описі).</param>
    [HttpGet("search")]
    public async Task<SearchResultDto> Search(string? q, string kind = "all", int minQuestions = 0, string sort = "new", string? topic = null)
    {
        string pattern = $"%{(q ?? "").Trim()}%";
        string topicPattern = $"%{(topic ?? "").Trim()}%";
        var result = new SearchResultDto();

        if (kind is "all" or "tests")
        {
            var tests = db.Tests.Where(t => t.Visibility == Visibility.Public && t.Questions.Count >= minQuestions)
                .Where(t => EF.Functions.ILike(t.Title, pattern) || EF.Functions.ILike(t.Topic ?? "", pattern))
                .Where(t => EF.Functions.ILike(t.Topic ?? "", topicPattern));
            tests = sort == "old" ? tests.OrderBy(t => t.CreatedAt) : tests.OrderByDescending(t => t.CreatedAt);
            result.Tests = await tests.Take(50).ToSummaries(db, UserId).ToListAsync();
        }

        if (kind is "all" or "decks")
        {
            var decks = db.Decks.Where(d => d.Visibility == Visibility.Public && d.Cards.Count >= minQuestions)
                .Where(d => EF.Functions.ILike(d.Title, pattern) || EF.Functions.ILike(d.Description ?? "", pattern))
                .Where(d => EF.Functions.ILike(d.Title, topicPattern) || EF.Functions.ILike(d.Description ?? "", topicPattern));
            decks = sort == "old" ? decks.OrderBy(d => d.CreatedAt) : decks.OrderByDescending(d => d.CreatedAt);
            result.Decks = await decks.Take(50).ToSummaries(db, UserId).ToListAsync();
        }
        return result;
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
