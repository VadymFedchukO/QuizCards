using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>Проходження тесту: продовження спроби, збереження відповідей, завершення, результат.</summary>
[Route("api/attempts")]
public class AttemptsController(AppDbContext db, AttemptService attempts) : ApiControllerBase
{
    /// <summary>Повернутися до незавершеної спроби (наприклад, після перезавантаження сторінки).</summary>
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<AttemptDto>> Get(Guid id)
    {
        var a = await attempts.LoadAttemptAsync(id);
        if (a is null || a.UserId != UserId) return NotFoundError("Спробу не знайдено");
        var t = (await attempts.LoadTestAsync(a.TestId))!;

        if (a.Status == AttemptStatus.InProgress && AttemptService.IsExpired(a))
            await attempts.FinishAsync(a, t, AttemptStatus.Expired);
        if (a.Status != AttemptStatus.InProgress)
            return Error("Спробу вже завершено", StatusCodes.Status409Conflict);

        return attempts.ToDto(a, t);
    }

    [HttpPut("{id:guid}/answers/{questionId:guid}")]
    public async Task<IActionResult> SaveAnswer(Guid id, Guid questionId, AnswerDto answer)
    {
        var a = await attempts.LoadAttemptAsync(id);
        if (a is null || a.UserId != UserId) return NotFoundError("Спробу не знайдено");
        if (a.Status != AttemptStatus.InProgress) return Error("Спробу вже завершено", StatusCodes.Status409Conflict);

        var t = (await attempts.LoadTestAsync(a.TestId))!;
        if (AttemptService.IsExpired(a))
        {
            // Час вийшов — відповідь не приймаємо, спробу закриваємо з тим, що встигли зберегти.
            await attempts.FinishAsync(a, t, AttemptStatus.Expired);
            return Error("Час на проходження вичерпано", StatusCodes.Status409Conflict);
        }
        if (!t.Questions.Any(q => q.Id == questionId)) return NotFoundError("Запитання не знайдено");

        await attempts.SaveAnswerAsync(a, questionId, answer);
        return NoContent();
    }

    [HttpPost("{id:guid}/finish")]
    public async Task<ActionResult<ResultDto>> Finish(Guid id)
    {
        var a = await attempts.LoadAttemptAsync(id);
        if (a is null || a.UserId != UserId) return NotFoundError("Спробу не знайдено");
        var t = (await attempts.LoadTestAsync(a.TestId))!;

        if (a.Status == AttemptStatus.InProgress)
            await attempts.FinishAsync(a, t, AttemptService.IsExpired(a) ? AttemptStatus.Expired : AttemptStatus.Finished);

        return attempts.ToResult(a, t, t.AuthorId == UserId);
    }

    [HttpGet("{id:guid}/result")]
    public async Task<ActionResult<ResultDto>> Result(Guid id)
    {
        var a = await attempts.LoadAttemptAsync(id);
        if (a is null) return NotFoundError("Спробу не знайдено");
        var t = (await attempts.LoadTestAsync(a.TestId))!;
        if (a.UserId != UserId && t.AuthorId != UserId) return Forbidden();
        if (a.Status == AttemptStatus.InProgress) return Error("Спробу ще не завершено", StatusCodes.Status409Conflict);

        return attempts.ToResult(a, t, t.AuthorId == UserId);
    }

    /// <summary>Історія власних спроб. archived=true — лише архів, інакше — лише видимі.</summary>
    [HttpGet("mine")]
    public async Task<List<AttemptHistoryDto>> Mine([FromQuery] bool archived = false) =>
        await db.Attempts.Where(a => a.UserId == UserId && a.Status != AttemptStatus.InProgress
                                     && (archived ? a.ArchivedAt != null : a.ArchivedAt == null))
            .OrderByDescending(a => archived ? a.ArchivedAt : a.FinishedAt)
            .Select(a => new AttemptHistoryDto
            {
                AttemptId = a.Id,
                TestId = a.TestId,
                TestTitle = a.Test.Title,
                Score = a.Score,
                MaxScore = a.MaxScore,
                Percent = a.MaxScore == 0 ? 0 : (int)Math.Round(a.Score / a.MaxScore * 100),
                FinishedAt = a.FinishedAt,
                ArchivedAt = a.ArchivedAt
            })
            .Take(500)
            .ToListAsync();

    /// <summary>Перенести спробу в архів. Дані не видаляються — їх можна відновити.</summary>
    [HttpPost("{id:guid}/archive")]
    public Task<IActionResult> Archive(Guid id) => SetArchived(a => a.Id == id, true);

    /// <summary>Повернути спробу з архіву в історію.</summary>
    [HttpPost("{id:guid}/restore")]
    public Task<IActionResult> Restore(Guid id) => SetArchived(a => a.Id == id, false);

    /// <summary>Перенести в архів усі спроби одного тесту.</summary>
    [HttpPost("by-test/{testId:guid}/archive")]
    public Task<IActionResult> ArchiveTest(Guid testId) => SetArchived(a => a.TestId == testId, true);

    /// <summary>Повернути з архіву всі спроби одного тесту.</summary>
    [HttpPost("by-test/{testId:guid}/restore")]
    public Task<IActionResult> RestoreTest(Guid testId) => SetArchived(a => a.TestId == testId, false);

    async Task<IActionResult> SetArchived(System.Linq.Expressions.Expression<Func<Attempt, bool>> filter, bool archive)
    {
        DateTimeOffset? at = archive ? DateTimeOffset.UtcNow : null;
        var n = await db.Attempts.Where(filter)
            .Where(a => a.UserId == UserId && a.Status != AttemptStatus.InProgress
                        && (archive ? a.ArchivedAt == null : a.ArchivedAt != null))
            .ExecuteUpdateAsync(u => u.SetProperty(a => a.ArchivedAt, at));
        return n == 0 ? NotFoundError("Спробу не знайдено") : NoContent();
    }
}
