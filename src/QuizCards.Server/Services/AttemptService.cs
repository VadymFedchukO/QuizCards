using Microsoft.EntityFrameworkCore;
using QuizCards.Server.Data;
using QuizCards.Shared;

namespace QuizCards.Server.Services;

/// <summary>Проходження тесту: початок спроби, збереження відповідей, підрахунок балів.</summary>
public class AttemptService(AppDbContext db)
{
    /// <summary>Запас часу на мережеву затримку після дедлайну.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(5);

    public Task<Test?> LoadTestAsync(Guid testId) =>
        db.Tests.Include(t => t.Questions).ThenInclude(q => q.Options).FirstOrDefaultAsync(t => t.Id == testId);

    public Task<Attempt?> LoadAttemptAsync(Guid attemptId) =>
        db.Attempts.Include(a => a.Answers).FirstOrDefaultAsync(a => a.Id == attemptId);

    /// <summary>Повертає незавершену спробу або створює нову. Помилка — якщо вичерпано спроби.</summary>
    public async Task<(Attempt? attempt, string? error)> StartAsync(Test test, Guid userId)
    {
        var current = await db.Attempts.Include(a => a.Answers)
            .FirstOrDefaultAsync(a => a.TestId == test.Id && a.UserId == userId && a.Status == AttemptStatus.InProgress);

        if (current != null)
        {
            if (!IsExpired(current)) return (current, null);
            await FinishAsync(current, test, AttemptStatus.Expired); // час вийшов, поки користувача не було
        }

        // Автор може проходити власний тест без обмеження спроб.
        if (test.MaxAttempts is int max && test.AuthorId != userId
            && await db.Attempts.CountAsync(a => a.TestId == test.Id && a.UserId == userId) >= max)
            return (null, $"Ви вже використали всі спроби ({max}).");

        var now = DateTimeOffset.UtcNow;
        var attempt = new Attempt
        {
            TestId = test.Id,
            UserId = userId,
            ShuffleSeed = Random.Shared.Next(),
            StartedAt = now,
            Deadline = test.TimeLimitSeconds is int sec ? now.AddSeconds(sec) : null,
            MaxScore = test.Questions.Sum(q => q.Points)
        };
        db.Attempts.Add(attempt);
        if (await db.TrySaveNewAsync()) return (attempt, null);

        // «Почати» натиснули кілька разів одночасно: спробу вже створив інший запит
        // (база дозволяє лише одну незавершену) — повертаємо саме її.
        var created = await db.Attempts.Include(a => a.Answers)
            .FirstAsync(a => a.TestId == test.Id && a.UserId == userId && a.Status == AttemptStatus.InProgress);
        return (created, null);
    }

    public static bool IsExpired(Attempt a) =>
        a.Deadline is DateTimeOffset d && DateTimeOffset.UtcNow > d + Grace;

    public AttemptDto ToDto(Attempt a, Test t) => new()
    {
        Id = a.Id,
        TestId = t.Id,
        TestTitle = t.Title,
        Deadline = a.Deadline,
        Questions = TestLogic.ToPlay(t, a.ShuffleSeed),
        SavedAnswers = a.Answers.ToDictionary(x => x.QuestionId, x => TestLogic.ParseAnswer(x.Response))
    };

    /// <summary>Зберігає (або перезаписує) відповідь на одне запитання. Перевірка — лише при завершенні.</summary>
    public async Task SaveAnswerAsync(Attempt a, Guid questionId, AnswerDto answer)
    {
        var existing = a.Answers.FirstOrDefault(x => x.QuestionId == questionId);
        if (existing is null)
        {
            existing = new AttemptAnswer { AttemptId = a.Id, QuestionId = questionId };
            db.AttemptAnswers.Add(existing);
        }
        existing.Response = TestLogic.SerializeAnswer(answer);
        existing.AnsweredAt = DateTimeOffset.UtcNow;
        if (await db.TrySaveNewAsync()) return;

        // Дві швидкі відповіді на одне запитання: першу відповідь щойно записав паралельний запит.
        // Оновлюємо вже створений рядок.
        existing = await db.AttemptAnswers.FirstAsync(x => x.AttemptId == a.Id && x.QuestionId == questionId);
        existing.Response = TestLogic.SerializeAnswer(answer);
        existing.AnsweredAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>Перевіряє всі відповіді, рахує бали і закриває спробу.</summary>
    public async Task FinishAsync(Attempt a, Test t, AttemptStatus status)
    {
        decimal score = 0;
        foreach (var q in t.Questions)
        {
            var row = a.Answers.FirstOrDefault(x => x.QuestionId == q.Id);
            if (row is null)
            {
                // Запитання без відповіді теж записуємо — воно рахується як неправильне в аналітиці.
                row = new AttemptAnswer { AttemptId = a.Id, QuestionId = q.Id };
                db.AttemptAnswers.Add(row);
            }

            double fraction = AnswerChecker.Check(q, TestLogic.ParseAnswer(row.Response));
            row.PointsAwarded = Math.Round(q.Points * (decimal)fraction, 2);
            row.IsCorrect = fraction >= 1;
            score += row.PointsAwarded;
        }

        a.Score = score;
        a.MaxScore = t.Questions.Sum(q => q.Points);
        a.Status = status;
        a.FinishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    /// <summary>Результат спроби. Правильні відповіді показуються, якщо автор дозволив (або дивиться сам автор).</summary>
    public ResultDto ToResult(Attempt a, Test t, bool viewerIsAuthor)
    {
        bool show = t.ShowAnswers || viewerIsAuthor;
        var ordered = TestLogic.ToPlay(t, a.ShuffleSeed).Select(p => t.Questions.First(q => q.Id == p.Id)).ToList();

        return new ResultDto
        {
            AttemptId = a.Id,
            TestId = t.Id,
            TestTitle = t.Title,
            Status = a.Status,
            Score = a.Score,
            MaxScore = a.MaxScore,
            Percent = TestLogic.Percent(a.Score, a.MaxScore),
            StartedAt = a.StartedAt,
            FinishedAt = a.FinishedAt,
            AnswersShown = show,
            Questions = ordered.Select((q, i) =>
            {
                var row = a.Answers.FirstOrDefault(x => x.QuestionId == q.Id);
                var answer = TestLogic.ParseAnswer(row?.Response ?? "{}");
                return new ResultQuestionDto
                {
                    Number = i + 1,
                    Text = q.Text,
                    Type = q.Type,
                    Points = q.Points,
                    PointsAwarded = row?.PointsAwarded ?? 0,
                    IsCorrect = row?.IsCorrect ?? false,
                    YourAnswer = TestLogic.DescribeAnswer(q, answer),
                    CorrectAnswer = show ? TestLogic.DescribeCorrect(q) : null
                };
            }).ToList()
        };
    }
}
