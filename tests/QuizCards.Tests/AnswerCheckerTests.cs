using QuizCards.Server.Data;
using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Tests;

/// <summary>Перевірка правил оцінювання для кожного типу запитання (табл. 2.5).</summary>
public class AnswerCheckerTests
{
    // ---------- Допоміжні методи для створення запитань ----------

    static Question Make(QuestionType type, params (string Text, bool Correct, string? Match)[] options) => new()
    {
        Type = type,
        Text = "Запитання",
        Options = options.Select((o, i) => new AnswerOption
        {
            Id = Guid.NewGuid(),
            Position = i,
            Text = o.Text,
            IsCorrect = o.Correct,
            MatchText = o.Match
        }).ToList()
    };

    static Question Choice(QuestionType type, params bool[] correct) =>
        Make(type, correct.Select((c, i) => ($"Варіант {i + 1}", c, (string?)null)).ToArray());

    static Question Texts(QuestionType type, params string[] answers) =>
        Make(type, answers.Select(a => (a, true, (string?)null)).ToArray());

    static Guid Id(Question q, int index) => q.Options[index].Id;

    // ---------- Одна відповідь / так-ні ----------

    [Fact]
    public void Single_correct_choice_scores_full()
    {
        var q = Choice(QuestionType.Single, false, true, false);
        Assert.Equal(1, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 1)] }));
    }

    [Fact]
    public void Single_wrong_or_several_choices_score_zero()
    {
        var q = Choice(QuestionType.Single, false, true, false);
        Assert.Equal(0, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 0)] }));
        Assert.Equal(0, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 0), Id(q, 1)] }));
        Assert.Equal(0, AnswerChecker.Check(q, new AnswerDto()));
    }

    [Fact]
    public void TrueFalse_is_checked_like_single()
    {
        var q = Make(QuestionType.TrueFalse, ("Так", false, null), ("Ні", true, null));
        Assert.Equal(1, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 1)] }));
        Assert.Equal(0, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 0)] }));
    }

    // ---------- Кілька відповідей ----------

    [Fact]
    public void Multiple_partial_credit_subtracts_wrong_choices()
    {
        var q = Choice(QuestionType.Multiple, true, true, false, false);

        Assert.Equal(1, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 0), Id(q, 1)] }));
        Assert.Equal(0.5, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 0)] }));
        // 2 правильні - 1 помилкова = 1 з 2
        Assert.Equal(0.5, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 0), Id(q, 1), Id(q, 2)] }));
        // не менше нуля
        Assert.Equal(0, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 0), Id(q, 2), Id(q, 3)] }));
    }

    [Fact]
    public void Multiple_without_partial_credit_needs_exact_set()
    {
        var q = Choice(QuestionType.Multiple, true, true, false);
        q.Settings.PartialCredit = false;

        Assert.Equal(0, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 0)] }));
        Assert.Equal(1, AnswerChecker.Check(q, new AnswerDto { SelectedOptionIds = [Id(q, 1), Id(q, 0)] }));
    }

    // ---------- Коротка відповідь ----------

    [Theory]
    [InlineData("Київ", 1)]
    [InlineData("  київ ", 1)]
    [InlineData("Kyiv", 1)]
    [InlineData("Львів", 0)]
    [InlineData("", 0)]
    public void ShortText_ignores_case_spaces_and_accepts_variants(string given, double expected)
    {
        var q = Texts(QuestionType.ShortText, "Київ; Kyiv");
        Assert.Equal(expected, AnswerChecker.Check(q, new AnswerDto { Text = given }));
    }

    [Fact]
    public void ShortText_case_sensitive_when_enabled()
    {
        var q = Texts(QuestionType.ShortText, "NaCl");
        q.Settings.CaseSensitive = true;
        Assert.Equal(0, AnswerChecker.Check(q, new AnswerDto { Text = "nacl" }));
        Assert.Equal(1, AnswerChecker.Check(q, new AnswerDto { Text = "NaCl" }));
    }

    // ---------- Відповідність ----------

    [Fact]
    public void Matching_scores_share_of_correct_pairs()
    {
        var q = Make(QuestionType.Matching,
            ("Київ", false, "Україна"), ("Париж", false, "Франція"), ("Рим", false, "Італія"), ("Берлін", false, "Німеччина"));

        var answer = new AnswerDto
        {
            Matches = new()
            {
                [Id(q, 0)] = "Україна",
                [Id(q, 1)] = "Франція",
                [Id(q, 2)] = "Німеччина", // помилка
            }
        };
        Assert.Equal(0.5, AnswerChecker.Check(q, answer));
    }

    // ---------- Послідовність ----------

    [Fact]
    public void Ordering_partial_counts_items_in_place()
    {
        var q = Texts(QuestionType.Ordering, "1", "2", "3", "4");
        var exact = new AnswerDto { Order = q.Options.Select(o => o.Id).ToList() };
        var twoSwapped = new AnswerDto { Order = [Id(q, 1), Id(q, 0), Id(q, 2), Id(q, 3)] };

        Assert.Equal(1, AnswerChecker.Check(q, exact));
        Assert.Equal(0.5, AnswerChecker.Check(q, twoSwapped));

        q.Settings.PartialCredit = false;
        Assert.Equal(0, AnswerChecker.Check(q, twoSwapped));
        Assert.Equal(0, AnswerChecker.Check(q, new AnswerDto())); // немає відповіді
    }

    // ---------- Пропуски ----------

    [Fact]
    public void FillBlanks_checks_each_blank()
    {
        var q = Texts(QuestionType.FillBlanks, "1991", "24 серпня; 24.08");
        q.Text = "Незалежність України проголошено ___ року, ___.";

        Assert.Equal(2, QuestionRules.CountBlanks(q.Text));
        Assert.Equal(1, AnswerChecker.Check(q, new AnswerDto { Blanks = ["1991", "24.08"] }));
        Assert.Equal(0.5, AnswerChecker.Check(q, new AnswerDto { Blanks = ["1991", "25 серпня"] }));
        Assert.Equal(0.5, AnswerChecker.Check(q, new AnswerDto { Blanks = ["1991"] }));
    }

    [Fact]
    public void Question_without_options_scores_zero() =>
        Assert.Equal(0, AnswerChecker.Check(new Question { Type = QuestionType.Single }, new AnswerDto()));
}
