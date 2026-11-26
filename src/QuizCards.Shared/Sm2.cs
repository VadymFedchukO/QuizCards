namespace QuizCards.Shared;

/// <summary>Стан картки для алгоритму інтервального повторення.</summary>
/// <param name="Repetitions">n — кількість успішних повторень поспіль.</param>
/// <param name="EaseFactor">EF — коефіцієнт легкості (на початку 2,5).</param>
/// <param name="IntervalDays">I — інтервал до наступного повторення, днів.</param>
public record Sm2State(int Repetitions, double EaseFactor, int IntervalDays)
{
    public static Sm2State New => new(0, Sm2.StartEase, 0);
}

/// <summary>
/// Алгоритм SM-2 (П. Возняк, 1990).
/// Лежить у Shared, щоб і сервер, і клієнт (підписи «через N дн.» на кнопках) рахували однаково.
/// </summary>
public static class Sm2
{
    public const double StartEase = 2.5;
    public const double MinEase = 1.3;

    /// <summary>Обчислює новий стан картки після відповіді з оцінкою q (0–5).</summary>
    public static Sm2State Review(Sm2State state, int q)
    {
        if (q is < 0 or > 5)
            throw new ArgumentOutOfRangeException(nameof(q), "Оцінка має бути від 0 до 5.");

        // Погана відповідь: починаємо повторення спочатку, EF не змінюємо.
        if (q < 3)
            return state with { Repetitions = 0, IntervalDays = 1 };

        // Формула (2.1): I(1) = 1, I(2) = 6, I(n) = I(n-1) * EF.
        int interval = state.Repetitions switch
        {
            0 => 1,
            1 => 6,
            _ => (int)Math.Round(state.IntervalDays * state.EaseFactor, MidpointRounding.AwayFromZero)
        };

        // Формула (2.2): EF' = EF + (0,1 - (5 - q) * (0,08 + (5 - q) * 0,02)), але не менше 1,3.
        double ease = state.EaseFactor + (0.1 - (5 - q) * (0.08 + (5 - q) * 0.02));
        ease = Math.Max(MinEase, Math.Round(ease, 2));

        return new Sm2State(state.Repetitions + 1, ease, interval);
    }

    /// <summary>Скільки днів до наступного показу, якщо натиснути цю кнопку.</summary>
    public static int PreviewDays(Sm2State state, ReviewGrade grade) => Review(state, (int)grade).IntervalDays;
}
