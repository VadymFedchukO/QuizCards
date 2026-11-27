using QuizCards.Shared;

namespace QuizCards.Server.Data;

// Сутності бази даних. Кожен клас = таблиця (назви таблиць і колонок — у snake_case).

/// <summary>Профіль користувача. Id збігається з id в auth.users (Supabase Auth).</summary>
public class Profile
{
    public Guid Id { get; set; }
    public string DisplayName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? AvatarUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Коли користувач востаннє заходив на сайт (для лічильника «користувачів за сьогодні»).</summary>
    public DateTimeOffset? LastSeenAt { get; set; }
}

public class Test
{
    public Guid Id { get; set; }
    public Guid AuthorId { get; set; }
    public Profile Author { get; set; } = null!;
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Topic { get; set; }
    public string? CoverUrl { get; set; }
    public Visibility Visibility { get; set; }

    /// <summary>Короткий код, за яким тест можна знайти (режим «За посиланням»).</summary>
    public string AccessCode { get; set; } = "";

    /// <summary>Хеш пароля для режиму «Приватний» (PBKDF2), null — пароль не встановлено.</summary>
    public string? PasswordHash { get; set; }

    /// <summary>Той самий пароль, зашифрований Data Protection, — щоб показати його автору. null — копії немає.</summary>
    public string? PasswordEncrypted { get; set; }
    public int? TimeLimitSeconds { get; set; }
    public int? MaxAttempts { get; set; }
    public bool ShuffleQuestions { get; set; }
    public bool ShuffleOptions { get; set; }
    public bool ShowAnswers { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<Question> Questions { get; set; } = new();
}

public class Question
{
    public Guid Id { get; set; }
    public Guid TestId { get; set; }
    public int Position { get; set; }
    public QuestionType Type { get; set; }
    public string Text { get; set; } = "";
    public string? ImageUrl { get; set; }
    public decimal Points { get; set; } = 1;

    /// <summary>Параметри, що залежать від типу (зберігаються в колонці jsonb).</summary>
    public QuestionSettings Settings { get; set; } = new();
    public List<AnswerOption> Options { get; set; } = new();
}

public class QuestionSettings
{
    public bool CaseSensitive { get; set; }
    public bool PartialCredit { get; set; } = true;
}

public class AnswerOption
{
    public Guid Id { get; set; }
    public Guid QuestionId { get; set; }

    /// <summary>Порядок варіанта. Для «послідовності» та «пропусків» це й є правильна позиція.</summary>
    public int Position { get; set; }
    public string Text { get; set; } = "";
    public bool IsCorrect { get; set; }

    /// <summary>Для «відповідності»: елемент правого стовпця.</summary>
    public string? MatchText { get; set; }
}

public class Attempt
{
    public Guid Id { get; set; }
    public Guid TestId { get; set; }
    public Test Test { get; set; } = null!;
    public Guid UserId { get; set; }
    public Profile User { get; set; } = null!;
    public AttemptStatus Status { get; set; } = AttemptStatus.InProgress;

    /// <summary>Зерно генератора: порядок запитань однаковий після перезавантаження сторінки.</summary>
    public int ShuffleSeed { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? Deadline { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public decimal Score { get; set; }
    public decimal MaxScore { get; set; }
    public List<AttemptAnswer> Answers { get; set; } = new();
}

public class AttemptAnswer
{
    public Guid Id { get; set; }
    public Guid AttemptId { get; set; }
    public Guid QuestionId { get; set; }

    /// <summary>Відповідь користувача у форматі JSON (AnswerDto).</summary>
    public string Response { get; set; } = "{}";
    public bool IsCorrect { get; set; }
    public decimal PointsAwarded { get; set; }
    public DateTimeOffset AnsweredAt { get; set; } = DateTimeOffset.UtcNow;
}

public class Deck
{
    public Guid Id { get; set; }
    public Guid AuthorId { get; set; }
    public Profile Author { get; set; } = null!;
    public Guid? SourceTestId { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Topic { get; set; }
    public Visibility Visibility { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<Card> Cards { get; set; } = new();
}

public class Card
{
    public Guid Id { get; set; }
    public Guid DeckId { get; set; }
    public int Position { get; set; }
    public string Front { get; set; } = "";
    public string Back { get; set; } = "";
    public string? ImageUrl { get; set; }
}

/// <summary>Стан вивчення картки конкретним користувачем (параметри SM-2).</summary>
public class CardProgress
{
    public Guid UserId { get; set; }
    public Guid CardId { get; set; }
    public Card Card { get; set; } = null!;
    public int Repetitions { get; set; }
    public double EaseFactor { get; set; } = Sm2.StartEase;
    public int IntervalDays { get; set; }
    public DateTimeOffset DueAt { get; set; }
    public DateTimeOffset? LastReviewedAt { get; set; }
}

/// <summary>Користувач правильно ввів пароль до «Приватного» тесту.</summary>
public class TestAccess
{
    public Guid UserId { get; set; }
    public Guid TestId { get; set; }
    public DateTimeOffset GrantedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Чужий тест або набір, збережений до власної бібліотеки.</summary>
public class SavedItem
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid? TestId { get; set; }
    public Test? Test { get; set; }
    public Guid? DeckId { get; set; }
    public Deck? Deck { get; set; }
    public DateTimeOffset SavedAt { get; set; } = DateTimeOffset.UtcNow;
}
