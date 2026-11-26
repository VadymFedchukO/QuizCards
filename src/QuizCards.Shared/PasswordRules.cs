namespace QuizCards.Shared;

/// <summary>
/// Вимоги до пароля. Ті самі правила показуються під полем на сторінці реєстрації
/// і перевіряються на сервері.
/// </summary>
public static class PasswordRules
{
    public const int MinLength = 6;

    public record Rule(string Text, Func<string, bool> IsMet);

    public static readonly Rule[] All =
    [
        new($"Не менше {MinLength} символів", p => p.Length >= MinLength),
        new("Хоча б одна латинська літера (A–Z)", p => p.Any(char.IsAsciiLetter)),
        new("Хоча б одна цифра (0–9)", p => p.Any(char.IsAsciiDigit))
    ];

    /// <summary>Перше невиконане правило або null, якщо пароль підходить.</summary>
    public static string? FirstError(string? password) =>
        All.FirstOrDefault(r => !r.IsMet(password ?? ""))?.Text;
}
