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

/// <summary>Стан спроби проходження тесту.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<AttemptStatus>))]
public enum AttemptStatus
{
    InProgress,
    Finished,
    Expired
}

/// <summary>Кнопки самооцінки під час вивчення карток (значення = оцінка q в алгоритмі SM-2).</summary>
public enum ReviewGrade
{
    Again = 1, // «Не пам'ятаю»
    Hard = 3,  // «Важко»
    Good = 4,  // «Добре»
    Easy = 5   // «Легко»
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

    public static string Of(Visibility visibility) => L.T(visibility switch
    {
        Visibility.Private => "Закритий",
        Visibility.Link => "За посиланням",
        Visibility.Public => "Публічний",
        Visibility.Password => "Приватний",
        _ => visibility.ToString()
    });

    public static string Of(ReviewGrade grade) => L.T(grade switch
    {
        ReviewGrade.Again => "Не пам'ятаю",
        ReviewGrade.Hard => "Важко",
        ReviewGrade.Good => "Добре",
        ReviewGrade.Easy => "Легко",
        _ => grade.ToString()
    });
}
