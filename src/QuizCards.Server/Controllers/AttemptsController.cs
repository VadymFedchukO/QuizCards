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

    /// <summary>Історія власних спроб.</summary>
    [HttpGet("mine")]
    public async Task<List<AttemptHistoryDto>> Mine() =>
        await db.Attempts.Where(a => a.UserId == UserId && a.Status != AttemptStatus.InProgress)
            .OrderByDescending(a => a.FinishedAt)
            .Select(a => new AttemptHistoryDto
            {
                AttemptId = a.Id,
                TestId = a.TestId,
                TestTitle = a.Test.Title,
                Score = a.Score,
                MaxScore = a.MaxScore,
                Percent = a.MaxScore == 0 ? 0 : (int)Math.Round(a.Score / a.MaxScore * 100),
                FinishedAt = a.FinishedAt
            })
            .Take(50)
            .ToListAsync();
}
