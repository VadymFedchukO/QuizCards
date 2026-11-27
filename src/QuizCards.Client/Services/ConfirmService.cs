namespace QuizCards.Client.Services;

/// <summary>Параметри вікна підтвердження.</summary>
public sealed record ConfirmOptions(
    string Message,
    string Title = "Підтвердження",
    string OkText = "Так",
    string CancelText = "Скасувати",
    bool Danger = false);

/// <summary>
/// Вікна підтвердження в стилі сайту замість браузерного confirm().
/// Сторінка викликає ConfirmAsync, а ConfirmHost (в App.razor) показує вікно
/// і повертає true, якщо користувач погодився.
/// </summary>
public sealed class ConfirmService
{
    TaskCompletionSource<bool>? pending;

    /// <summary>Поточне вікно; null — нічого не показано.</summary>
    public ConfirmOptions? Current { get; private set; }

    /// <summary>Сповіщає ConfirmHost, що треба перемалюватися.</summary>
    public event Action? Changed;

    public Task<bool> ConfirmAsync(string message, string title = "Підтвердження",
        string okText = "Так", bool danger = false)
        => ConfirmAsync(new ConfirmOptions(message, title, okText, Danger: danger));

    public Task<bool> ConfirmAsync(ConfirmOptions options)
    {
        // Якщо попереднє вікно ще відкрите — вважаємо його скасованим.
        pending?.TrySetResult(false);
        pending = new TaskCompletionSource<bool>();
        Current = options;
        Changed?.Invoke();
        return pending.Task;
    }

    public void Close(bool result)
    {
        var p = pending;
        pending = null;
        Current = null;
        Changed?.Invoke();
        p?.TrySetResult(result);
    }
}
