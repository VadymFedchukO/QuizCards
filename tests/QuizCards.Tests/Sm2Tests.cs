using QuizCards.Shared;

namespace QuizCards.Tests;

/// <summary>Перевірка алгоритму SM-2 (формули 2.1 і 2.2, приклад із табл. 2.6).</summary>
public class Sm2Tests
{
    [Fact]
    public void Sequence_from_table_2_6_gives_expected_intervals_and_ease()
    {
        int[] grades = [4, 4, 5, 3, 1];
        int[] expectedInterval = [1, 6, 15, 39, 1];
        double[] expectedEase = [2.5, 2.5, 2.6, 2.46, 2.46];

        var state = Sm2State.New;
        for (int i = 0; i < grades.Length; i++)
        {
            state = Sm2.Review(state, grades[i]);
            Assert.Equal(expectedInterval[i], state.IntervalDays);
            Assert.Equal(expectedEase[i], state.EaseFactor, precision: 2);
        }
        Assert.Equal(0, state.Repetitions); // після оцінки 1 повторення починаються спочатку
    }

    [Fact]
    public void Ease_factor_never_drops_below_minimum()
    {
        var state = Sm2State.New;
        for (int i = 0; i < 20; i++) state = Sm2.Review(state, 3);
        Assert.Equal(Sm2.MinEase, state.EaseFactor, precision: 2);
    }

    [Fact]
    public void Bad_grade_resets_repetitions_and_keeps_ease()
    {
        var state = new Sm2State(5, 2.2, 40);
        var next = Sm2.Review(state, 2);
        Assert.Equal(0, next.Repetitions);
        Assert.Equal(1, next.IntervalDays);
        Assert.Equal(2.2, next.EaseFactor, precision: 2);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(6)]
    public void Grade_outside_0_5_is_rejected(int q) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Sm2.Review(Sm2State.New, q));

    [Fact]
    public void Preview_matches_review()
    {
        var state = new Sm2State(2, 2.5, 6);
        Assert.Equal(Sm2.Review(state, 5).IntervalDays, Sm2.PreviewDays(state, ReviewGrade.Easy));
        Assert.Equal(1, Sm2.PreviewDays(state, ReviewGrade.Again));
    }
}
