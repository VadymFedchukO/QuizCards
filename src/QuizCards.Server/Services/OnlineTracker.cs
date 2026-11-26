using System.Collections.Concurrent;

namespace QuizCards.Server.Services;

/// <summary>
/// Хто зараз онлайн. Пам'ятає (лише в пам'яті сервера) час останнього запиту кожного користувача.
/// Онлайн — той, хто робив запит за останні <see cref="Window"/>. Після перезапуску сервера лічильник починається з нуля.
/// </summary>
public class OnlineTracker
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    readonly ConcurrentDictionary<Guid, DateTimeOffset> _lastSeen = new();

    public void Touch(Guid userId) => _lastSeen[userId] = DateTimeOffset.UtcNow;

    public int Count()
    {
        var cutoff = DateTimeOffset.UtcNow - Window;
        int count = 0;
        foreach (var (id, seen) in _lastSeen)
        {
            if (seen >= cutoff) count++;
            else _lastSeen.TryRemove(id, out _); // прибираємо тих, хто давно пішов
        }
        return count;
    }
}
