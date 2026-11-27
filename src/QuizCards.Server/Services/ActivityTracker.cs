using System.Collections.Concurrent;

namespace QuizCards.Server.Services;

/// <summary>
/// Лічильник «користувачів за сьогодні». Час останнього візиту зберігається в profiles.last_seen_at,
/// а тут (у пам'яті) лише пам'ятаємо, коли востаннє писали в базу, щоб не оновлювати її на кожен запит.
/// </summary>
public class ActivityTracker
{
    static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(10);
    static readonly TimeZoneInfo Kyiv = TimeZoneInfo.FindSystemTimeZoneById("Europe/Kyiv");

    readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastSaved = new();

    /// <summary>Чи треба записати візит у базу: вперше після запуску, після паузи або коли настав новий день.</summary>
    public bool ShouldSave(Guid userId) =>
        !(_lastSaved.TryGetValue(userId, out var saved) && DateTimeOffset.UtcNow - saved < SaveEvery && saved >= StartOfToday());

    /// <summary>Візит записано в базу. Викликати лише після успішного запису (профіль може ще не існувати).</summary>
    public void MarkSaved(Guid userId, DateTimeOffset at) => _lastSaved[userId] = at;

    /// <summary>Початок поточної доби за київським часом (в UTC).</summary>
    public static DateTimeOffset StartOfToday()
    {
        var local = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, Kyiv);
        return new DateTimeOffset(local.Date, local.Offset).ToUniversalTime();
    }
}
