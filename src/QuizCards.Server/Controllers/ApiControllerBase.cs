using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using QuizCards.Shared;

namespace QuizCards.Server.Controllers;

/// <summary>Спільна основа для всіх контролерів: лише для користувачів, що увійшли.</summary>
[ApiController]
[Authorize]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>Ідентифікатор поточного користувача (поле "sub" у JWT від Supabase).</summary>
    protected Guid UserId => Guid.Parse(User.FindFirst("sub")!.Value);

    /// <summary>Відповідь з помилкою, яку клієнт покаже користувачу.</summary>
    protected ObjectResult Error(string message, int status = StatusCodes.Status400BadRequest, string? code = null) =>
        StatusCode(status, new ApiError(message, code));

    protected ObjectResult NotFoundError(string what = "Не знайдено") => Error(what, StatusCodes.Status404NotFound);

    protected ObjectResult Forbidden() => Error("Немає доступу", StatusCodes.Status403Forbidden);
}
