using System.Collections.Concurrent;

namespace QuizCards.Server.Services;

/// <summary>
/// Лічильник невдалих спроб ввести код підтвердження (для кожної пошти окремо).
/// Після MaxAttempts невдалих спроб надсилається новий код, а лічильник обнуляється.
/// Зберігається в пам'яті сервера — для навчального проєкту цього достатньо.
/// </summary>
public class VerifyAttempts
{
    public const int MaxAttempts = 10;

    readonly ConcurrentDictionary<string, int> _failed = new();

    static string Key(string email) => email.Trim().ToLowerInvariant();

    /// <summary>Записує невдалу спробу. Повертає true, якщо ліміт вичерпано.</summary>
    public bool RegisterFailure(string email) =>
        _failed.AddOrUpdate(Key(email), 1, (_, n) => n + 1) >= MaxAttempts;

    public void Reset(string email) => _failed.TryRemove(Key(email), out _);
}
