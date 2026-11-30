using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>Набори карток і вивчення з інтервальним повторенням (SM-2).</summary>
[Route("api")]
public class DecksController(AppDbContext db) : ApiControllerBase
{
    /// <summary>Скільки нових карток показувати за один сеанс.</summary>
    public const int NewCardsPerSession = 20;

    [HttpGet("decks/{id:guid}")]
    public async Task<ActionResult<DeckDetailsDto>> Get(Guid id)
    {
        var d = await db.Decks.Include(x => x.Author).Include(x => x.Cards).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFoundError("Набір не знайдено");
        if (!await CanViewAsync(d)) return Forbidden();

        var cardIds = d.Cards.Select(c => c.Id).ToList();
        var progress = await db.CardProgress.Where(p => p.UserId == UserId && cardIds.Contains(p.CardId)).ToListAsync();
        var now = DateTimeOffset.UtcNow;

        return new DeckDetailsDto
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
            IsMine = d.AuthorId == UserId,
            IsSaved = await db.SavedItems.AnyAsync(s => s.UserId == UserId && s.DeckId == id),
            SourceTestId = d.SourceTestId,
            Cards = d.Cards.OrderBy(c => c.Position).Select(c => new CardDto { Id = c.Id, Front = c.Front, Back = c.Back, ImageUrl = c.ImageUrl }).ToList(),
            NewCount = d.Cards.Count - progress.Count,
            LearningCount = progress.Count(p => p.IntervalDays < 21),   // інтервал менше 3 тижнів — ще вивчається
            LearnedCount = progress.Count(p => p.IntervalDays >= 21),
            DueCount = progress.Count(p => p.DueAt <= now)
        };
    }

    [HttpGet("decks/{id:guid}/edit")]
    public async Task<ActionResult<DeckEditDto>> GetForEdit(Guid id)
    {
        var d = await db.Decks.Include(x => x.Cards).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFoundError("Набір не знайдено");
        if (d.AuthorId != UserId) return Forbidden();
        return new DeckEditDto
        {
            Id = d.Id,
            Title = d.Title,
            Description = d.Description,
            Topic = d.Topic,
            CoverUrl = d.CoverUrl,
            Visibility = d.Visibility,
            Cards = d.Cards.OrderBy(c => c.Position).Select(c => new CardEditDto { Id = c.Id, Front = c.Front, Back = c.Back, ImageUrl = c.ImageUrl }).ToList()
        };
    }

    [HttpPost("decks")]
    public async Task<ActionResult<Guid>> Create(DeckEditDto dto)
    {
        if (Validate(dto) is string err) return Error(err);
        var d = new Deck { AuthorId = UserId };
        Apply(d, dto);
        db.Decks.Add(d);
        await db.SaveChangesAsync();
        return d.Id;
    }

    [HttpPut("decks/{id:guid}")]
    public async Task<IActionResult> Update(Guid id, DeckEditDto dto)
    {
        if (Validate(dto) is string err) return Error(err);
        var d = await db.Decks.Include(x => x.Cards).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFoundError("Набір не знайдено");
        if (d.AuthorId != UserId) return Forbidden();
        Apply(d, dto);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpDelete("decks/{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var d = await db.Decks.FindAsync(id);
        if (d is null) return NotFoundError("Набір не знайдено");
        if (d.AuthorId != UserId) return Forbidden();
        db.Decks.Remove(d);
        await db.SaveChangesAsync();
        return NoContent();
    }

    [HttpPost("decks/{id:guid}/save")]
    public async Task<IActionResult> Save(Guid id)
    {
        var d = await db.Decks.FindAsync(id);
        if (d is null || !await CanViewAsync(d)) return NotFoundError("Набір не знайдено");
        if (!await db.SavedItems.AnyAsync(s => s.UserId == UserId && s.DeckId == id))
        {
            db.SavedItems.Add(new SavedItem { UserId = UserId, DeckId = id });
            await db.TrySaveNewAsync();
        }
        return NoContent();
    }

    [HttpDelete("decks/{id:guid}/save")]
    public async Task<IActionResult> Unsave(Guid id)
    {
        await db.SavedItems.Where(s => s.UserId == UserId && s.DeckId == id).ExecuteDeleteAsync();
        return NoContent();
    }

    /// <summary>Картки для сеансу: спершу ті, яким настав час повторення, потім нові.</summary>
    [HttpGet("decks/{id:guid}/study")]
    public async Task<ActionResult<List<StudyCardDto>>> Study(Guid id)
    {
        var d = await db.Decks.Include(x => x.Cards).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFoundError("Набір не знайдено");
        if (!await CanViewAsync(d)) return Forbidden();

        var cardIds = d.Cards.Select(c => c.Id).ToList();
        var progress = await db.CardProgress.Where(p => p.UserId == UserId && cardIds.Contains(p.CardId))
            .ToDictionaryAsync(p => p.CardId);
        var now = DateTimeOffset.UtcNow;

        var due = d.Cards
            .Where(c => progress.TryGetValue(c.Id, out var p) && p.DueAt <= now)
            .OrderBy(c => progress[c.Id].DueAt)
            .Select(c => ToStudy(c, progress[c.Id]));

        var fresh = d.Cards
            .Where(c => !progress.ContainsKey(c.Id))
            .OrderBy(c => c.Position)
            .Take(NewCardsPerSession)
            .Select(c => ToStudy(c, null));

        return due.Concat(fresh).ToList();
    }

    /// <summary>Самооцінка картки: розрахунок наступного повторення за SM-2.</summary>
    [HttpPost("cards/{id:guid}/review")]
    public async Task<ActionResult<ReviewResultDto>> Review(Guid id, ReviewRequest req)
    {
        if (req.Quality is < 0 or > 5) return Error("Оцінка має бути від 0 до 5.");

        var card = await db.Cards.FindAsync(id);
        if (card is null) return NotFoundError("Картку не знайдено");
        var deck = await db.Decks.FindAsync(card.DeckId);
        if (deck is null || !await CanViewAsync(deck)) return Forbidden();

        var p = await ApplyReviewAsync(id, req.Quality);
        // Першу оцінку картки паралельно вже записав інший запит — рахуємо від збереженого стану.
        if (!await db.TrySaveNewAsync())
        {
            p = await ApplyReviewAsync(id, req.Quality);
            await db.SaveChangesAsync();
        }
        return new ReviewResultDto(p.IntervalDays, p.DueAt);
    }

    /// <summary>Знаходить (або створює) прогрес картки і застосовує до нього оцінку за SM-2.</summary>
    async Task<CardProgress> ApplyReviewAsync(Guid cardId, int quality)
    {
        var p = await db.CardProgress.FindAsync(UserId, cardId);
        if (p is null)
        {
            p = new CardProgress { UserId = UserId, CardId = cardId };
            db.CardProgress.Add(p);
        }

        var next = Sm2.Review(new Sm2State(p.Repetitions, p.EaseFactor, p.IntervalDays), quality);
        var now = DateTimeOffset.UtcNow;
        p.Repetitions = next.Repetitions;
        p.EaseFactor = next.EaseFactor;
        p.IntervalDays = next.IntervalDays;
        p.LastReviewedAt = now;
        p.DueAt = now.AddDays(next.IntervalDays);
        return p;
    }

    /// <summary>Чи може користувач відкрити набір: за видимістю або тому, що набір надано його групі.</summary>
    async Task<bool> CanViewAsync(Deck d) =>
        Queries.CanView(d.AuthorId, d.Visibility, UserId)
        || await db.GroupDecks.AnyAsync(gd => gd.DeckId == d.Id
            && db.GroupMembers.Any(m => m.GroupId == gd.GroupId && m.UserId == UserId));

    static StudyCardDto ToStudy(Card c, CardProgress? p) => new()
    {
        Id = c.Id,
        Front = c.Front,
        Back = c.Back,
        ImageUrl = c.ImageUrl,
        IsNew = p is null,
        Repetitions = p?.Repetitions ?? 0,
        EaseFactor = p?.EaseFactor ?? Sm2.StartEase,
        IntervalDays = p?.IntervalDays ?? 0
    };

    static string? Validate(DeckEditDto d)
    {
        if (string.IsNullOrWhiteSpace(d.Title)) return "Вкажіть назву набору.";
        if (d.Description?.Trim().Length > Limits.Description) return $"Опис не може бути довшим за {Limits.Description} символів.";
        if (d.Cards.Count == 0) return "Додайте хоча б одну картку.";
        if (!VisibilityOptions.ForDecks.Contains(d.Visibility)) return "Оберіть, хто бачить набір.";
        for (int i = 0; i < d.Cards.Count; i++)
            if (string.IsNullOrWhiteSpace(d.Cards[i].Front) || string.IsNullOrWhiteSpace(d.Cards[i].Back))
                return $"Картка {i + 1}: заповніть обидві сторони.";
        return null;
    }

    static void Apply(Deck d, DeckEditDto dto)
    {
        d.Title = dto.Title.Trim();
        d.Description = string.IsNullOrWhiteSpace(dto.Description) ? null : dto.Description.Trim();
        d.Topic = string.IsNullOrWhiteSpace(dto.Topic) ? null : dto.Topic.Trim();
        d.CoverUrl = string.IsNullOrWhiteSpace(dto.CoverUrl) ? null : dto.CoverUrl;
        d.Visibility = dto.Visibility;

        var keep = dto.Cards.Where(c => c.Id.HasValue).Select(c => c.Id!.Value).ToHashSet();
        d.Cards.RemoveAll(c => !keep.Contains(c.Id));
        for (int i = 0; i < dto.Cards.Count; i++)
        {
            var cd = dto.Cards[i];
            var c = d.Cards.FirstOrDefault(x => cd.Id.HasValue && x.Id == cd.Id.Value);
            if (c is null)
            {
                c = new Card();
                d.Cards.Add(c);
            }
            c.Position = i;
            c.Front = cd.Front.Trim();
            c.Back = cd.Back.Trim();
            c.ImageUrl = string.IsNullOrWhiteSpace(cd.ImageUrl) ? null : cd.ImageUrl;
        }
    }
}
