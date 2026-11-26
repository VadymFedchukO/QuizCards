using System.Text.RegularExpressions;

namespace QuizCards.Shared;

/// <summary>Правила, спільні для редактора (клієнт) і перевірки (сервер).</summary>
public static class QuestionRules
{
    /// <summary>Маркер пропуску в тексті запитання «Заповнення пропусків».</summary>
    public const string Blank = "___";

    /// <summary>Скільки пропусків «___» у тексті.</summary>
    public static int CountBlanks(string? text) =>
        Regex.Matches(text ?? "", Regex.Escape(Blank)).Count;

    /// <summary>Ділить текст на частини між пропусками (для показу полів введення).</summary>
    public static string[] SplitByBlanks(string? text) =>
        (text ?? "").Split(Blank);
}
