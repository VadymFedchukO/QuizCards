using System.Text.RegularExpressions;
using QuizCards.Shared;

namespace QuizCards.Tests;

/// <summary>L.Lang — статична властивість, тому ці тести не запускаємо паралельно з іншими.</summary>
[CollectionDefinition(nameof(LocalizationTests), DisableParallelization = true)]
public class LocalizationCollection;

/// <summary>Перемикач мов: переклад рядків, шаблонів, множини і повідомлень сервера.</summary>
[Collection(nameof(LocalizationTests))]
public class LocalizationTests : IDisposable
{
    public LocalizationTests() => L.Lang = L.English;
    public void Dispose() => L.Lang = L.Ukrainian;

    [Fact]
    public void Ukrainian_ReturnsTextAsIs()
    {
        L.Lang = L.Ukrainian;
        Assert.Equal("Головна", L.T("Головна"));
        Assert.Equal("5 учасників", L.P(5, "учасник", "учасники", "учасників"));
        Assert.Equal("Неправильний пароль.", L.Server("Неправильний пароль."));
    }

    [Fact]
    public void English_TranslatesAndKeepsSurroundingSpaces()
    {
        Assert.Equal("Home", L.T("Головна"));
        Assert.Equal(" Home ", L.T(" Головна "));
        Assert.Equal("Текст без перекладу", L.T("Текст без перекладу"));
    }

    [Fact]
    public void English_ScoreAndAnalyticsHeading()
    {
        Assert.Equal("of", L.T("із"));
        Assert.Equal("Questions", L.T("Запитання тесту"));
    }

    [Fact]
    public void English_FormatsTemplates() =>
        Assert.Equal("Question 2 of 10", L.F("Запитання {0} з {1}", 2, 10));

    [Theory]
    [InlineData(1, "1 member")]
    [InlineData(3, "3 members")]
    [InlineData(21, "21 members")]
    public void English_Plural(int n, string expected) =>
        Assert.Equal(expected, L.P(n, "учасник", "учасники", "учасників"));

    [Theory]
    [InlineData("Неправильний пароль.", "Wrong password.")]
    [InlineData("Ви вже використали всі спроби (3).", "You have already used all attempts (3).")]
    [InlineData("Запитання 4: введіть текст запитання.", "Question 4: enter the question text.")]
    [InlineData("Пароль не підходить: Не менше 6 символів", "The password is not valid: At least 6 characters")]
    [InlineData("Невідоме повідомлення", "Невідоме повідомлення")]
    public void English_TranslatesServerMessages(string uk, string en) => Assert.Equal(en, L.Server(uk));

    [Fact]
    public void Dictionary_PlaceholdersMatch()
    {
        var placeholder = new Regex(@"\{\d+\}");
        foreach (var (uk, en) in En.Words)
        {
            var a = placeholder.Matches(uk).Select(m => m.Value).Order();
            var b = placeholder.Matches(en).Select(m => m.Value).Order();
            Assert.True(a.SequenceEqual(b), $"Різні підстановки: «{uk}» → «{en}»");
            if (uk.Contains('|')) Assert.Equal(2, en.Split('|').Length);
        }
    }

    [Fact]
    public void Dictionary_CoversTopicsAndNames()
    {
        foreach (var topic in Topics.All) Assert.True(En.Words.ContainsKey(topic), topic);
        foreach (var type in Enum.GetValues<QuestionType>()) Assert.DoesNotMatch("[А-Яа-яІіЇїЄє]", Names.Of(type));
        foreach (var rule in PasswordRules.All) Assert.DoesNotMatch("[А-Яа-яІіЇїЄє]", L.Server(rule.Text));
    }
}
