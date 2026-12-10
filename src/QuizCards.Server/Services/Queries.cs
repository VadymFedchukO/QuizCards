using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Shared;

namespace QuizCards.Server.Services;

/// <summary>Типові запити до бази: перетворення тестів і наборів у короткі картки для списків.</summary>
public static class Queries
{
    public static IQueryable<TestSummaryDto> ToSummaries(this IQueryable<Test> tests, AppDbContext db, Guid userId) =>
        tests.Select(t => new TestSummaryDto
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
            IsMine = t.AuthorId == userId,
            IsSaved = db.SavedItems.Any(s => s.UserId == userId && s.TestId == t.Id)
        });

    public static IQueryable<DeckSummaryDto> ToSummaries(this IQueryable<Deck> decks, AppDbContext db, Guid userId) =>
        decks.Select(d => new DeckSummaryDto
        {
            Id = d.Id,
            Title = d.Title,
            Description = d.Description,
            Topic = d.Topic,
            CoverUrl = d.CoverUrl,
            AuthorName = d.Author.DisplayName,
            CardCount = d.Cards.Count,
            Visibility = d.Visibility,
            CreatedAt = d.CreatedAt,
            IsMine = d.AuthorId == userId,
            IsSaved = db.SavedItems.Any(s => s.UserId == userId && s.DeckId == d.Id)
        });

    /// <summary>Чи може користувач відкрити матеріал: автор бачить завжди, інші — якщо він не приватний.</summary>
    public static bool CanView(Guid authorId, Visibility visibility, Guid userId) =>
        authorId == userId || visibility != Visibility.Private;

    /// <summary>Короткий код доступу без схожих символів (0/O, 1/I).</summary>
    /// <summary>Тип облікового запису користувача (null — ще не обрано).</summary>
    public static Task<UserRole?> RoleOfAsync(this AppDbContext db, Guid userId) =>
        db.Profiles.Where(p => p.Id == userId).Select(p => p.Role).FirstOrDefaultAsync();

    public static string NewAccessCode()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        return new string(Enumerable.Range(0, 6).Select(_ => alphabet[Random.Shared.Next(alphabet.Length)]).ToArray());
    }
}
