using QuizCards.Shared;

namespace QuizCards.Server.Data;

// Сутності бази даних. Кожен клас = таблиця (назви таблиць і колонок — у snake_case).

/// <summary>Профіль користувача. Id збігається з id в auth.users (Supabase Auth).</summary>
public class Profile
{
    public Guid Id { get; set; }

    /// <summary>Коротке публічне ID, яке бачить користувач: 6 унікальних символів (цифри й літери).</summary>
    public string PublicId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? AvatarUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Коли користувач востаннє заходив на сайт (для лічильника «користувачів за сьогодні»).</summary>
    public DateTimeOffset? LastSeenAt { get; set; }

    /// <summary>Тип облікового запису (учень / викладач); null — ще не обрано при першому вході.</summary>
    public UserRole? Role { get; set; }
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

    /// <summary>Коли користувач переніс спробу в архів. null — спроба видима в історії; архів можна відновити.</summary>
    public DateTimeOffset? ArchivedAt { get; set; }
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
    /// <summary>Заставка набору — вертикальне фото у форматі екрана телефона.</summary>
    public string? CoverUrl { get; set; }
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

/// <summary>Група користувачів. До неї приєднуються за кодом або за назвою.</summary>
public class Group
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";

    /// <summary>Короткий код для приєднання (як у тестів).</summary>
    public string Code { get; set; } = "";
    public Guid OwnerId { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// Хеш пароля приватної групи; null — група відкрита.
    /// Приватну групу не видно в пошуку за назвою (лише за точним кодом), а приєднатися можна тільки з паролем.
    /// </summary>
    public string? PasswordHash { get; set; }

    /// <summary>Зашифрована копія пароля — щоб автор групи міг його подивитися і передати учасникам.</summary>
    public string? PasswordEncrypted { get; set; }

    public List<GroupMember> Members { get; set; } = new();
}

/// <summary>Учасник групи (автор групи теж є учасником).</summary>
public class GroupMember
{
    public Guid GroupId { get; set; }
    public Guid UserId { get; set; }
    public DateTimeOffset JoinedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>Автор групи дозволив цьому учаснику додавати свої тести в групу.</summary>
    public bool CanShare { get; set; }
}

/// <summary>Тест, наданий групі. Учасники групи можуть його відкрити й пройти (без пароля).</summary>
public class GroupTest
{
    public Guid GroupId { get; set; }
    public Guid TestId { get; set; }
    public Test Test { get; set; } = null!;

    /// <summary>Хто додав тест (автор групи або учасник з дозволом).</summary>
    public Guid AddedById { get; set; }
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>До якого моменту тест доступний групі; null — доки існує група.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }
}

/// <summary>Набір флешкарток, наданий групі. Учасники групи можуть його відкрити й вивчати, навіть якщо він приватний.</summary>
public class GroupDeck
{
    public Guid GroupId { get; set; }
    public Guid DeckId { get; set; }
    public Deck Deck { get; set; } = null!;

    /// <summary>Хто додав набір (автор групи або учасник з дозволом).</summary>
    public Guid AddedById { get; set; }
    public DateTimeOffset AddedAt { get; set; } = DateTimeOffset.UtcNow;
}

/// <summary>Оцінка, яку викладач виставив учню за тест у групі вручну (замість обчисленої автоматично).</summary>
public class GroupGrade
{
    public Guid GroupId { get; set; }
    public Guid TestId { get; set; }
    public Guid UserId { get; set; }
    /// <summary>1–12; null — лишається автоматична оцінка, збережено лише коментар.</summary>
    public int? Grade { get; set; }
    public string? Comment { get; set; }
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}
