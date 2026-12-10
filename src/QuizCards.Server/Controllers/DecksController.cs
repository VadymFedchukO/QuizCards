using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>Набори карток: перегляд, створення, редагування.</summary>
[Route("api")]
public class DecksController(AppDbContext db) : ApiControllerBase
{
    [HttpGet("decks/{id:guid}")]
    public async Task<ActionResult<DeckDetailsDto>> Get(Guid id)
    {
        var d = await db.Decks.Include(x => x.Author).Include(x => x.Cards).FirstOrDefaultAsync(x => x.Id == id);
        if (d is null) return NotFoundError("Набір не знайдено");
        if (!await CanViewAsync(d)) return Forbidden();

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
            Cards = d.Cards.OrderBy(c => c.Position).Select(c => new CardDto { Id = c.Id, Front = c.Front, Back = c.Back, ImageUrl = c.ImageUrl }).ToList()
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
        if (!RoleRules.CanUse(await db.RoleOfAsync(UserId), dto.Visibility)) return Error(RoleRules.PublishError);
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
        if (dto.Visibility != d.Visibility && !RoleRules.CanUse(await db.RoleOfAsync(UserId), dto.Visibility))
            return Error(RoleRules.PublishError);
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

    /// <summary>Чи може користувач відкрити набір: за видимістю або тому, що набір надано його групі.</summary>
    async Task<bool> CanViewAsync(Deck d) =>
        Queries.CanView(d.AuthorId, d.Visibility, UserId)
        || await db.GroupDecks.AnyAsync(gd => gd.DeckId == d.Id
            && db.GroupMembers.Any(m => m.GroupId == gd.GroupId && m.UserId == UserId));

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
