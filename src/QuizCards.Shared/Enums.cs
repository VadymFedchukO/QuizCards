using System.Text.Json.Serialization;

namespace QuizCards.Shared;

/// <summary>Тип запитання в тесті.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<QuestionType>))]
public enum QuestionType
{
    Single,      // одна правильна відповідь
    Multiple,    // кілька правильних відповідей
    TrueFalse,   // «так / ні»
    ShortText,   // коротка текстова відповідь
    Matching,    // встановлення відповідності
    Ordering,    // встановлення послідовності
    FillBlanks   // заповнення пропусків
}

/// <summary>Хто може бачити тест або набір карток.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<Visibility>))]
public enum Visibility
{
    Private,  // «Закритий»: лише автор
    Link,     // «За посиланням»: усі, хто має посилання або код (лише для наборів карток)
    Public,   // «Публічний»: усі, видно в пошуку
    Password  // «Приватний»: за посиланням або кодом, але відкривається лише після введення пароля (для тестів)
}

public static class VisibilityOptions
{
    /// <summary>Варіанти, які можна обрати для тесту.</summary>
    public static readonly Visibility[] ForTests = { Visibility.Private, Visibility.Password, Visibility.Public };

    /// <summary>Варіанти, які можна обрати для набору карток.</summary>
    public static readonly Visibility[] ForDecks = { Visibility.Private, Visibility.Link, Visibility.Public };
}

/// <summary>Обмеження довжини текстових полів (спільні для клієнта й сервера).</summary>
public static class Limits
{
    /// <summary>Максимальна кількість символів в описі тесту або набору карток.</summary>
    public const int Description = 500;
}

/// <summary>Тип облікового запису: від нього залежать вікно застосунку і права.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<UserRole>))]
public enum UserRole
{
    Student,  // учень або той, хто навчається сам: створює матеріали для себе, проходить тести, вступає в групи
    Teacher   // викладач: публікує матеріали, створює групи-класи, веде журнал оцінок
}

/// <summary>Права, що залежать від типу облікового запису (спільні для клієнта й сервера).</summary>
public static class RoleRules
{
    /// <summary>Чи може користувач обрати цю видимість. «Публічний» (видно в пошуку) — лише для викладачів.</summary>
    public static bool CanUse(UserRole? role, Visibility visibility) =>
        visibility != Visibility.Public || role == UserRole.Teacher;

    /// <summary>Створювати групи-класи може лише викладач.</summary>
    public static bool CanCreateGroups(UserRole? role) => role == UserRole.Teacher;

    public const string PublishError = "Публікувати матеріали в загальному пошуку можуть лише викладачі.";
    public const string GroupError = "Створювати групи можуть лише викладачі.";
}

/// <summary>Переведення відсотка правильних відповідей в оцінку за 12-бальною шкалою.</summary>
public static class Grades
{
    public const int Max = 12;

    /// <summary>Кожен бал відповідає 1/12 шкали з округленням: 12 балів — від 96 %, 6 — від 46 %, 1 — менше ніж 13 %.</summary>
    public static int FromPercent(int percent)
    {
        percent = Math.Clamp(percent, 0, 100);
        return Math.Clamp((int)Math.Round(percent * Max / 100.0, MidpointRounding.AwayFromZero), 1, Max);
    }

    /// <summary>Рівень навчальних досягнень: початковий (1–3), середній (4–6), достатній (7–9), високий (10–12).</summary>
    public static string Level(int grade) => grade switch
    {
        <= 3 => "Початковий",
        <= 6 => "Середній",
        <= 9 => "Достатній",
        _ => "Високий"
    };
}

/// <summary>Стан спроби проходження тесту.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AttemptStatus>))]
public enum AttemptStatus
{
    InProgress,
    Finished,
    Expired
}

/// <summary>Назви для інтерфейсу (українською або англійською — див. L).</summary>
public static class Names
{
    public static string Of(QuestionType type) => L.T(type switch
    {
        QuestionType.Single => "Одна правильна відповідь",
        QuestionType.Multiple => "Кілька правильних відповідей",
        QuestionType.TrueFalse => "Так / ні",
        QuestionType.ShortText => "Коротка відповідь",
        QuestionType.Matching => "Встановлення відповідності",
        QuestionType.Ordering => "Встановлення послідовності",
        QuestionType.FillBlanks => "Заповнення пропусків",
        _ => type.ToString()
    });

    public static string Of(UserRole role) => L.T(role == UserRole.Teacher ? "Викладач" : "Учень");

    public static string Of(Visibility visibility) => L.T(visibility switch
    {
        Visibility.Private => "Закритий",
        Visibility.Link => "За посиланням",
        Visibility.Public => "Публічний",
        Visibility.Password => "Приватний",
        _ => visibility.ToString()
    });
}
