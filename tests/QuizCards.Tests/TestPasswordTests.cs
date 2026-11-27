using QuizCards.Server.Services;
using QuizCards.Shared;

namespace QuizCards.Tests;

/// <summary>Режим «Приватний»: хешування пароля і перевірка редактора.</summary>
public class TestPasswordTests
{
    [Fact]
    public void Correct_password_is_accepted_wrong_is_rejected()
    {
        var hash = PasswordHasher.Hash("секрет42");
        Assert.True(PasswordHasher.Verify("секрет42", hash));
        Assert.False(PasswordHasher.Verify("секрет43", hash));
        Assert.DoesNotContain("секрет42", hash);
    }

    [Fact]
    public void Same_password_gives_different_hashes()
    {
        Assert.NotEqual(PasswordHasher.Hash("1234"), PasswordHasher.Hash("1234"));
    }

    static TestEditDto Valid(Visibility v, string? password = null) => new()
    {
        Title = "Тест",
        Description = "Опис",
        Topic = "Фізика",
        Visibility = v,
        Password = password,
        Questions =
        [
            new QuestionEditDto
            {
                Type = QuestionType.TrueFalse, Text = "Земля кругла?",
                Options = [new OptionEditDto { Text = "Так", IsCorrect = true }, new OptionEditDto { Text = "Ні" }]
            }
        ]
    };

    [Fact]
    public void Private_test_requires_password()
    {
        Assert.NotNull(TestLogic.Validate(Valid(Visibility.Password)));
        Assert.NotNull(TestLogic.Validate(Valid(Visibility.Password, "12")));
        Assert.Null(TestLogic.Validate(Valid(Visibility.Password, "1234")));
        Assert.Null(TestLogic.Validate(Valid(Visibility.Password), hasPassword: true));
        Assert.Null(TestLogic.Validate(Valid(Visibility.Private)));
        Assert.NotNull(TestLogic.Validate(Valid(Visibility.Link)));
    }
}
