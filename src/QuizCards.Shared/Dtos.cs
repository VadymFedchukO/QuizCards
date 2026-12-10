namespace QuizCards.Shared;

// Об'єкти передачі даних (DTO) між клієнтом і сервером.
// Використовуються в обох проєктах, тому описані один раз.

/// <summary>Повідомлення про помилку від сервера. Code — для особливих випадків (наприклад, «email_not_confirmed»).</summary>
public record ApiError(string Message, string? Code = null);

// ---------- Вхід і профіль ----------

public class RegisterRequest
{
    public string DisplayName { get; set; } = "";
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

public class LoginRequest
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

public record RefreshRequest(string RefreshToken);

/// <summary>Відповідь на реєстрацію: або одразу сеанс, або потрібно ввести код із листа.</summary>
public record RegisterResponse(bool NeedsConfirmation, AuthResponse? Session);

public record VerifyCodeRequest(string Email, string Code);

public record ResendCodeRequest(string Email);

/// <summary>Новий пароль за кодом із листа «Забули пароль?».</summary>
public record ResetPasswordRequest(string Email, string Code, string NewPassword);

/// <summary>Після входу через Google: токен доступу передається в заголовку, тут — решта сеансу.</summary>
public record OAuthSessionRequest(string RefreshToken, int ExpiresIn);

public record AuthResponse(
    string AccessToken,
    string RefreshToken,
    DateTimeOffset ExpiresAt,
    Guid UserId,
    string Email,
    string DisplayName,
    string? AvatarUrl = null,
    UserRole? Role = null);

public class ProfileDto
{
    public Guid Id { get; set; }
    public string PublicId { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Email { get; set; } = "";
    public string? AvatarUrl { get; set; }
    /// <summary>Тип облікового запису; null — користувач ще не обрав (перший вхід).</summary>
    public UserRole? Role { get; set; }
}

/// <summary>Вибір або зміна типу облікового запису.</summary>
public record SetRoleRequest(UserRole Role);

/// <summary>Коротка особиста аналітика на сторінці профілю.</summary>
public class ProfileStatsDto
{
    /// <summary>Сумарний час проходження тестів (секунди).</summary>
    public long StudySeconds { get; set; }
    /// <summary>Скільки різних тестів пройдено.</summary>
    public int TestsPassed { get; set; }
    /// <summary>Скільки всього завершених спроб.</summary>
    public int AttemptsCount { get; set; }
    /// <summary>Тема, тести якої проходили найчастіше (null — немає даних).</summary>
    public string? FavoriteTopic { get; set; }
    public int FavoriteTopicAttempts { get; set; }
    public int MyTests { get; set; }
    public int MyDecks { get; set; }
}

public record UploadResult(string Url);

// ---------- Тести: редагування ----------

public class TestEditDto
{
    public Guid? Id { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Topic { get; set; }
    public string? CoverUrl { get; set; }
    public Visibility Visibility { get; set; } = Visibility.Private;
    public int? TimeLimitSeconds { get; set; }
    public int? MaxAttempts { get; set; }
    public bool ShuffleQuestions { get; set; }
    public bool ShuffleOptions { get; set; }
    public bool ShowAnswers { get; set; } = true;

    /// <summary>Новий пароль для режиму «Приватний». Порожньо — залишити попередній.</summary>
    public string? Password { get; set; }

    /// <summary>Чи вже встановлено пароль (лише для читання, сервер його не повертає).</summary>
    public bool HasPassword { get; set; }

    public List<QuestionEditDto> Questions { get; set; } = new();
}

public class QuestionEditDto
{
    public Guid? Id { get; set; }
    public QuestionType Type { get; set; } = QuestionType.Single;
    public string Text { get; set; } = "";
    public string? ImageUrl { get; set; }
    public decimal Points { get; set; } = 1;

    /// <summary>Для короткої відповіді: враховувати великі/малі літери.</summary>
    public bool CaseSensitive { get; set; }

    /// <summary>Для кількох відповідей і послідовності: нараховувати частину балу.</summary>
    public bool PartialCredit { get; set; } = true;

    /// <summary>
    /// Варіанти. Значення залежить від типу:
    /// Single/Multiple/TrueFalse — варіанти з позначкою IsCorrect;
    /// ShortText — допустимі правильні відповіді;
    /// Matching — пара Text (ліворуч) і MatchText (праворуч);
    /// Ordering — елементи у правильному порядку;
    /// FillBlanks — правильна відповідь для кожного пропуску «___» по порядку
    /// (кілька варіантів можна розділити крапкою з комою).
    /// </summary>
    public List<OptionEditDto> Options { get; set; } = new();
}

public class OptionEditDto
{
    public Guid? Id { get; set; }
    public string Text { get; set; } = "";
    public bool IsCorrect { get; set; }
    public string? MatchText { get; set; }
}

// ---------- Тести: перегляд ----------

public class TestSummaryDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Topic { get; set; }
    public string? CoverUrl { get; set; }
    public string AuthorName { get; set; } = "";
    public int QuestionCount { get; set; }
    public Visibility Visibility { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public bool IsMine { get; set; }
    public bool IsSaved { get; set; }
}

public class TestDetailsDto : TestSummaryDto
{
    public string AccessCode { get; set; } = "";
    public int? TimeLimitSeconds { get; set; }
    public int? MaxAttempts { get; set; }
    public int AttemptsUsed { get; set; }
    public Guid? InProgressAttemptId { get; set; }

    /// <summary>Лише для автора: чи встановлено пароль і сам пароль (null — збереженої копії немає).</summary>
    public bool HasPassword { get; set; }
    public string? Password { get; set; }

    /// <summary>Тест «Приватний», і користувач ще не ввів пароль.</summary>
    public bool Locked { get; set; }
}

public class UnlockDto
{
    public string Password { get; set; } = "";
}

// ---------- Проходження тесту ----------

public class AnswerDto
{
    public List<Guid> SelectedOptionIds { get; set; } = new();
    public string? Text { get; set; }
    public List<string> Blanks { get; set; } = new();
    public List<Guid> Order { get; set; } = new();
    public Dictionary<Guid, string> Matches { get; set; } = new();
}

public class PlayOptionDto
{
    public Guid Id { get; set; }
    public string Text { get; set; } = "";
}

public class PlayQuestionDto
{
    public Guid Id { get; set; }
    public QuestionType Type { get; set; }
    public string Text { get; set; } = "";
    public string? ImageUrl { get; set; }
    public decimal Points { get; set; }
    public List<PlayOptionDto> Options { get; set; } = new();

    /// <summary>Для відповідності: перемішаний правий стовпець.</summary>
    public List<string> MatchChoices { get; set; } = new();

    /// <summary>Для пропусків: скільки полів показати.</summary>
    public int BlankCount { get; set; }
}

public class AttemptDto
{
    public Guid Id { get; set; }
    public Guid TestId { get; set; }
    public string TestTitle { get; set; } = "";
    public DateTimeOffset? Deadline { get; set; }
    public List<PlayQuestionDto> Questions { get; set; } = new();
    public Dictionary<Guid, AnswerDto> SavedAnswers { get; set; } = new();
}

public class ResultQuestionDto
{
    public int Number { get; set; }
    public string Text { get; set; } = "";
    public QuestionType Type { get; set; }
    public decimal Points { get; set; }
    public decimal PointsAwarded { get; set; }
    public bool IsCorrect { get; set; }
    public string YourAnswer { get; set; } = "";
    public string? CorrectAnswer { get; set; }
}

public class ResultDto
{
    public Guid AttemptId { get; set; }
    public Guid TestId { get; set; }
    public string TestTitle { get; set; } = "";
    public AttemptStatus Status { get; set; }
    public decimal Score { get; set; }
    public decimal MaxScore { get; set; }
    public int Percent { get; set; }
    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public bool AnswersShown { get; set; }
    public List<ResultQuestionDto> Questions { get; set; } = new();
}

public class AttemptHistoryDto
{
    public Guid AttemptId { get; set; }
    public Guid TestId { get; set; }
    public string TestTitle { get; set; } = "";
    public decimal Score { get; set; }
    public decimal MaxScore { get; set; }
    public int Percent { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    public DateTimeOffset? ArchivedAt { get; set; }
}

/// <summary>Запис в історії на головній: пройдений або розпочатий тест.</summary>
public class HistoryItemDto
{
    public Guid ItemId { get; set; }
    public string Title { get; set; } = "";
    /// <summary>Тема тесту (може бути порожньою).</summary>
    public string? Topic { get; set; }
    /// <summary>Для тесту — спроба (посилання на результат).</summary>
    public Guid? AttemptId { get; set; }
    public decimal Score { get; set; }
    public decimal MaxScore { get; set; }
    public int Percent { get; set; }
    /// <summary>Тест розпочато, але не завершено (можна продовжити).</summary>
    public bool Unfinished { get; set; }
    public int AnsweredCount { get; set; }
    public int QuestionCount { get; set; }
    /// <summary>Для завершеного тесту — скільки відповідей правильні.</summary>
    public int CorrectCount { get; set; }
    /// <summary>Для тесту — коли розпочато спробу (разом з Date дає час проходження).</summary>
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset Date { get; set; }
}

// ---------- Аналітика ----------

public class AnalyticsAttemptDto
{
    public string UserName { get; set; } = "";
    public decimal Score { get; set; }
    public decimal MaxScore { get; set; }
    public int Percent { get; set; }
    public DateTimeOffset? FinishedAt { get; set; }
    /// <summary>Час проходження в секундах (null, якщо невідомий).</summary>
    public int? DurationSeconds { get; set; }
}

public class AnalyticsQuestionDto
{
    public int Number { get; set; }
    public string Text { get; set; } = "";
    public int AnswersCount { get; set; }
    public int CorrectPercent { get; set; }
    public bool IsHard { get; set; }
}

public class AnalyticsDto
{
    public Guid TestId { get; set; }
    public string Title { get; set; } = "";
    public int AttemptCount { get; set; }
    public int AveragePercent { get; set; }
    /// <summary>Середній час проходження в секундах (null, якщо немає спроб із відомою тривалістю).</summary>
    public int? AverageSeconds { get; set; }

    /// <summary>Кількість спроб у діапазонах 0–19 %, 20–39 %, …, 80–100 %.</summary>
    public int[] Distribution { get; set; } = new int[5];
    public List<AnalyticsAttemptDto> Attempts { get; set; } = new();
    public List<AnalyticsQuestionDto> Questions { get; set; } = new();
}

// ---------- Набори карток ----------

public class CardEditDto
{
    public Guid? Id { get; set; }
    public string Front { get; set; } = "";
    public string Back { get; set; } = "";
    public string? ImageUrl { get; set; }
}

public class DeckEditDto
{
    public Guid? Id { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Topic { get; set; }
    public string? CoverUrl { get; set; }
    public Visibility Visibility { get; set; } = Visibility.Private;
    public List<CardEditDto> Cards { get; set; } = new();
}

public class DeckSummaryDto
{
    public Guid Id { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Topic { get; set; }
    public string? CoverUrl { get; set; }
    public string AuthorName { get; set; } = "";
    public int CardCount { get; set; }
    public Visibility Visibility { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public bool IsMine { get; set; }
    public bool IsSaved { get; set; }
}

public class CardDto
{
    public Guid Id { get; set; }
    public string Front { get; set; } = "";
    public string Back { get; set; } = "";
    public string? ImageUrl { get; set; }
}

public class DeckDetailsDto : DeckSummaryDto
{
    public Guid? SourceTestId { get; set; }
    public List<CardDto> Cards { get; set; } = new();
}

// ---------- Головна та бібліотека ----------

public class HomeDto
{
    public string DisplayName { get; set; } = "";

    // Загальна статистика платформи
    public int PublicTests { get; set; }
    public int PublicCards { get; set; }
    public int UsersToday { get; set; }

    public List<TestSummaryDto> RecentTests { get; set; } = new();
    public List<DeckSummaryDto> RecentDecks { get; set; } = new();
    public List<AttemptHistoryDto> RecentAttempts { get; set; } = new();
}

public class LibraryDto
{
    public List<TestSummaryDto> MyTests { get; set; } = new();
    public List<TestSummaryDto> SavedTests { get; set; } = new();
    public List<DeckSummaryDto> MyDecks { get; set; } = new();
}

/// <summary>Блок «Може вас зацікавити» на головній: тести й набори карток усіх тем упереміш.</summary>
public class DiscoverDto
{
    public List<DiscoverItemDto> Items { get; set; } = new();
}

/// <summary>Елемент змішаного ряду: заповнене рівно одне з полів.</summary>
public class DiscoverItemDto
{
    public TestSummaryDto? Test { get; set; }
    public DeckSummaryDto? Deck { get; set; }
}

public class SearchResultDto
{
    public List<TestSummaryDto> Tests { get; set; } = new();
    public List<DeckSummaryDto> Decks { get; set; } = new();
}

/// <summary>Група у списку «Групи».</summary>
public class GroupDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Код показуємо лише учасникам групи.</summary>
    public string Code { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public int MemberCount { get; set; }
    public int TestCount { get; set; }
    public bool IsOwner { get; set; }
    public bool IsMember { get; set; }
    /// <summary>Приватна група: приєднатися можна лише з паролем.</summary>
    public bool IsPrivate { get; set; }
}

/// <summary>Сторінка групи: учасники і надані тести.</summary>
public class GroupDetailsDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string Code { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public bool IsOwner { get; set; }
    /// <summary>Чи може поточний користувач додавати тести (автор — завжди).</summary>
    public bool CanShare { get; set; }
    public bool IsPrivate { get; set; }
    /// <summary>Пароль приватної групи — лише для автора групи (null, якщо копії немає).</summary>
    public string? Password { get; set; }
    public List<GroupMemberDto> Members { get; set; } = new();
    public List<GroupTestDto> Tests { get; set; } = new();
    public List<GroupDeckDto> Decks { get; set; } = new();
}

public class GroupMemberDto
{
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public string? AvatarUrl { get; set; }
    public bool IsOwner { get; set; }
    public bool CanShare { get; set; }
}

public class GroupTestDto
{
    public TestSummaryDto Test { get; set; } = new();
    public string AddedByName { get; set; } = "";
    public DateTimeOffset AddedAt { get; set; }
    /// <summary>До якого моменту тест доступний групі; null — доки існує група.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }
    /// <summary>Прибрати тест може автор групи або той, хто його додав.</summary>
    public bool CanRemove { get; set; }
}

/// <summary>Набір флешкарток, наданий групі.</summary>
public class GroupDeckDto
{
    public DeckSummaryDto Deck { get; set; } = new();
    public string AddedByName { get; set; } = "";
    public DateTimeOffset AddedAt { get; set; }
    /// <summary>Прибрати набір може автор групи або той, хто його додав.</summary>
    public bool CanRemove { get; set; }
}

/// <summary>Історія проходжень тестів, які будь-коли надавали групі (зокрема тимчасово чи вже прибрані).</summary>
public class GroupHistoryDto
{
    public List<GroupHistoryTestDto> Tests { get; set; } = new();
}

public class GroupHistoryTestDto
{
    public Guid TestId { get; set; }
    public string Title { get; set; } = "";
    public string AddedByName { get; set; } = "";
    public DateTimeOffset AddedAt { get; set; }
    /// <summary>Коли доступ групи закінчився або закінчиться; null — доки існує група.</summary>
    public DateTimeOffset? ExpiresAt { get; set; }
    /// <summary>Тест і зараз доступний групі.</summary>
    public bool IsActive { get; set; }
    /// <summary>Поточний користувач бачить спроби всіх учасників (автор групи або той, хто надав тест), інакше — лише свої.</summary>
    public bool SeesAll { get; set; }
    public int AttemptCount { get; set; }
    public int ParticipantCount { get; set; }
    public int AveragePercent { get; set; }
    public int BestPercent { get; set; }
    /// <summary>Середній час проходження в секундах (null, якщо немає спроб із відомою тривалістю).</summary>
    public int? AverageSeconds { get; set; }
    public List<AnalyticsAttemptDto> Attempts { get; set; } = new();
}

/// <param name="Password">Пароль приватної групи; порожній — група відкрита.</param>
public record CreateGroupRequest(string Name, string? Password = null);
/// <param name="Password">Пароль, якщо група приватна.</param>
public record JoinGroupRequest(string? Password = null);
/// <param name="Password">Новий пароль; порожній — зробити групу відкритою.</param>
public record SetGroupPasswordRequest(string? Password);
/// <param name="ExpiresAt">До якого моменту тест доступний групі; null — доки існує група.</param>
public record AddGroupTestRequest(Guid TestId, DateTimeOffset? ExpiresAt = null);
public record AddGroupDeckRequest(Guid DeckId);
public record SetCanShareRequest(bool CanShare);

// ---------- Кабінет викладача: журнал оцінок ----------

/// <summary>Журнал оцінок групи: учні × тести, надані групі.</summary>
public class GradebookDto
{
    public Guid GroupId { get; set; }
    public string GroupName { get; set; } = "";
    public List<GradebookTestDto> Tests { get; set; } = new();
    public List<GradebookStudentDto> Students { get; set; } = new();
}

public class GradebookTestDto
{
    public Guid TestId { get; set; }
    public string Title { get; set; } = "";
    public DateTimeOffset AddedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
}

public class GradebookStudentDto
{
    public Guid UserId { get; set; }
    public string Name { get; set; } = "";
    public string? AvatarUrl { get; set; }
    /// <summary>Клітинки в тому самому порядку, що й Tests.</summary>
    public List<GradeCellDto> Cells { get; set; } = new();
    /// <summary>Середня оцінка за виставленими клітинками (null — оцінок ще немає).</summary>
    public double? Average { get; set; }
}

public class GradeCellDto
{
    public Guid TestId { get; set; }
    /// <summary>Найкращий відсоток серед завершених спроб у час, поки тест був наданий групі.</summary>
    public int? BestPercent { get; set; }
    public int Attempts { get; set; }
    /// <summary>Оцінка, обчислена з відсотка за 12-бальною шкалою.</summary>
    public int? AutoGrade { get; set; }
    /// <summary>Оцінка, яку викладач виставив вручну (має перевагу над автоматичною).</summary>
    public int? ManualGrade { get; set; }
    public string? Comment { get; set; }
    /// <summary>Підсумкова оцінка: ручна, якщо є, інакше автоматична.</summary>
    public int? Grade => ManualGrade ?? AutoGrade;
}

/// <param name="Grade">1–12 або null, щоб повернути автоматичну оцінку.</param>
public record SetGradeRequest(Guid TestId, Guid UserId, int? Grade, string? Comment);

// ---------- Вікно учня: мої завдання ----------

[System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<AssignmentStatus>))]
public enum AssignmentStatus
{
    Todo,     // ще не виконано, термін не минув
    Done,     // є завершена спроба
    Overdue   // термін минув, а спроби немає
}

/// <summary>Тест, наданий учню через групу.</summary>
public class AssignmentDto
{
    public Guid TestId { get; set; }
    public string Title { get; set; } = "";
    public string? Topic { get; set; }
    public int QuestionCount { get; set; }
    public Guid GroupId { get; set; }
    public string GroupName { get; set; } = "";
    public string TeacherName { get; set; } = "";
    public DateTimeOffset AddedAt { get; set; }
    public DateTimeOffset? ExpiresAt { get; set; }
    public AssignmentStatus Status { get; set; }
    public int? BestPercent { get; set; }
    public int? Grade { get; set; }
    public string? Comment { get; set; }
}
