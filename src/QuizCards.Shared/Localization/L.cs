using System.Text.RegularExpressions;

namespace QuizCards.Shared;

/// <summary>
/// Мова інтерфейсу: українська (основна) або англійська.
/// Ключ перекладу — сам український текст: <c>L.T("Головна")</c> поверне «Home», якщо обрано англійську,
/// і «Головна» — якщо українську або якщо перекладу ще немає. Англійські відповідники — у словнику <see cref="En"/>.
/// Мову обирає клієнт під час запуску (Program.cs); сервер завжди працює українською.
/// </summary>
public static class L
{
    public const string Ukrainian = "uk";
    public const string English = "en";

    /// <summary>Поточна мова: "uk" або "en".</summary>
    public static string Lang { get; set; } = Ukrainian;

    public static bool IsEnglish => Lang == English;

    /// <summary>Переклад тексту. Пробіли на початку й у кінці зберігаються.</summary>
    public static string T(string uk)
    {
        if (!IsEnglish || string.IsNullOrEmpty(uk)) return uk;
        if (En.Words.TryGetValue(uk, out var en)) return en;

        var trimmed = uk.Trim();
        if (trimmed.Length == uk.Length || !En.Words.TryGetValue(trimmed, out en)) return uk;
        var before = uk[..(uk.Length - uk.TrimStart().Length)];
        var after = uk[uk.TrimEnd().Length..];
        return before + en + after;
    }

    /// <summary>Переклад шаблону з підстановками: <c>L.F("Запитання {0} з {1}", 2, 10)</c>.</summary>
    public static string F(string ukFormat, params object?[] args) => string.Format(T(ukFormat), args);

    /// <summary>
    /// Число з правильною формою слова: «1 учасник / 3 учасники / 5 учасників» або «1 participant / 5 participants».
    /// Англійські форми беруться зі словника за ключем «учасник|учасники|учасників» у вигляді «participant|participants».
    /// </summary>
    public static string P(int n, string one, string few, string many)
    {
        if (IsEnglish && En.Words.TryGetValue($"{one}|{few}|{many}", out var en))
        {
            var forms = en.Split('|');
            return $"{n} {(n == 1 ? forms[0] : forms[^1])}";
        }

        int last = n % 10, lastTwo = n % 100;
        var form = last == 1 && lastTwo != 11 ? one
            : last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14) ? few
            : many;
        return $"{n} {form}";
    }

    static readonly Regex Number = new(@"\d+(?:[.,]\d+)?", RegexOptions.Compiled);

    /// <summary>
    /// Переклад повідомлення від сервера (сервер завжди відповідає українською).
    /// Спершу шукаємо текст цілком; якщо в ньому є числа — шукаємо шаблон, де числа замінено на {0}, {1}…;
    /// повідомлення виду «Запитання 3: введіть текст» перекладаємо частинами до і після двокрапки.
    /// </summary>
    public static string Server(string? message)
    {
        if (string.IsNullOrEmpty(message) || !IsEnglish) return message ?? "";
        if (TryTranslate(message, out var en)) return en;

        int colon = message.IndexOf(": ", StringComparison.Ordinal);
        if (colon > 0)
        {
            var head = message[..(colon + 1)];          // «Запитання 3:» — ключ без пробілу в кінці
            var tail = message[(colon + 2)..];
            if (TryTranslate(head, out var h))
                return h + " " + (TryTranslate(tail, out var t) || TryTranslate(Capitalize(tail), out t) ? t : tail);
        }
        return message;
    }

    static bool TryTranslate(string uk, out string en)
    {
        if (En.Words.TryGetValue(uk, out en!)) return true;

        var numbers = Number.Matches(uk).Select(m => (object)m.Value).ToArray();
        if (numbers.Length > 0)
        {
            int i = 0;
            var template = Number.Replace(uk, _ => "{" + i++ + "}");
            if (En.Words.TryGetValue(template, out var format))
            {
                en = string.Format(format, numbers);
                return true;
            }
        }
        en = uk;
        return false;
    }

    static string Capitalize(string s) => s.Length == 0 ? s : char.ToUpper(s[0]) + s[1..];
}
