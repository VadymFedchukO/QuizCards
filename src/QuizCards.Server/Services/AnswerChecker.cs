using System.Text.RegularExpressions;
using QuizCards.Server.Data;
using QuizCards.Shared;

namespace QuizCards.Server.Services;

/// <summary>
/// Перевірка відповідей. Для кожного типу запитання — своє правило (табл. 2.5 курсової).
/// Повертає частку від 0 до 1: 1 — повністю правильно, 0 — неправильно.
/// </summary>
public static class AnswerChecker
{
    /// <summary>Маркер пропуску в тексті запитання типу FillBlanks.</summary>
    public const string Blank = QuestionRules.Blank;

    public static double Check(Question question, AnswerDto answer)
    {
        var options = question.Options.OrderBy(o => o.Position).ToList();
        if (options.Count == 0) return 0;

        return question.Type switch
        {
            QuestionType.Single or QuestionType.TrueFalse => CheckSingle(options, answer),
            QuestionType.Multiple => CheckMultiple(options, answer, question.Settings.PartialCredit),
            QuestionType.ShortText => CheckShortText(options, answer, question.Settings.CaseSensitive),
            QuestionType.Matching => CheckMatching(options, answer),
            QuestionType.Ordering => CheckOrdering(options, answer, question.Settings.PartialCredit),
            QuestionType.FillBlanks => CheckBlanks(options, answer, question.Settings.CaseSensitive),
            _ => 0
        };
    }

    // Обрано рівно один варіант, і він правильний.
    static double CheckSingle(List<AnswerOption> options, AnswerDto a)
    {
        if (a.SelectedOptionIds.Count != 1) return 0;
        return options.Any(o => o.IsCorrect && o.Id == a.SelectedOptionIds[0]) ? 1 : 0;
    }

    // (правильно обрані - помилково обрані) / кількість правильних, але не менше 0.
    static double CheckMultiple(List<AnswerOption> options, AnswerDto a, bool partial)
    {
        var correct = options.Where(o => o.IsCorrect).Select(o => o.Id).ToHashSet();
        var selected = a.SelectedOptionIds.ToHashSet();
        if (correct.Count == 0) return 0;

        if (!partial) return correct.SetEquals(selected) ? 1 : 0;

        int right = selected.Count(correct.Contains);
        int wrong = selected.Count - right;
        return Math.Max(0, (double)(right - wrong) / correct.Count);
    }

    // Відповідь збігається з одним із допустимих варіантів (після нормалізації).
    static double CheckShortText(List<AnswerOption> options, AnswerDto a, bool caseSensitive)
    {
        string given = Normalize(a.Text, caseSensitive);
        if (given.Length == 0) return 0;
        return options.SelectMany(o => Variants(o.Text)).Any(v => Normalize(v, caseSensitive) == given) ? 1 : 0;
    }

    // Частка правильно зіставлених пар.
    static double CheckMatching(List<AnswerOption> options, AnswerDto a)
    {
        int ok = options.Count(o =>
            a.Matches.TryGetValue(o.Id, out var chosen) &&
            Normalize(chosen, false) == Normalize(o.MatchText, false));
        return (double)ok / options.Count;
    }

    // Повний збіг порядку або (за налаштуванням) частка елементів на своїх місцях.
    static double CheckOrdering(List<AnswerOption> options, AnswerDto a, bool partial)
    {
        var correctOrder = options.Select(o => o.Id).ToList();
        if (a.Order.Count != correctOrder.Count) return 0;

        int onPlace = correctOrder.Where((id, i) => a.Order[i] == id).Count();
        if (!partial) return onPlace == correctOrder.Count ? 1 : 0;
        return (double)onPlace / correctOrder.Count;
    }

    // Кожен пропуск перевіряється як коротка відповідь.
    static double CheckBlanks(List<AnswerOption> options, AnswerDto a, bool caseSensitive)
    {
        int ok = 0;
        for (int i = 0; i < options.Count; i++)
        {
            string given = i < a.Blanks.Count ? Normalize(a.Blanks[i], caseSensitive) : "";
            if (given.Length > 0 && Variants(options[i].Text).Any(v => Normalize(v, caseSensitive) == given))
                ok++;
        }
        return (double)ok / options.Count;
    }

    /// <summary>Кількість пропусків «___» у тексті.</summary>
    public static int CountBlanks(string text) => QuestionRules.CountBlanks(text);

    /// <summary>Варіанти правильної відповіді розділяються «;».</summary>
    public static IEnumerable<string> Variants(string text) =>
        (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Прибирає зайві пробіли та (якщо треба) різницю великих/малих літер.</summary>
    public static string Normalize(string? text, bool caseSensitive)
    {
        string s = Regex.Replace((text ?? "").Trim(), @"\s+", " ");
        return caseSensitive ? s : s.ToLowerInvariant();
    }
}
