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
    Private, // лише автор
    Link,    // усі, хто має посилання або код
    Public   // усі, видно в пошуку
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

/// <summary>Українські назви для інтерфейсу.</summary>
public static class Names
{
    public static string Of(QuestionType type) => type switch
    {
        QuestionType.Single => "Одна правильна відповідь",
        QuestionType.Multiple => "Кілька правильних відповідей",
        QuestionType.TrueFalse => "Так / ні",
        QuestionType.ShortText => "Коротка відповідь",
        QuestionType.Matching => "Встановлення відповідності",
        QuestionType.Ordering => "Встановлення послідовності",
        QuestionType.FillBlanks => "Заповнення пропусків",
        _ => type.ToString()
    };

    public static string Of(Visibility visibility) => visibility switch
    {
        Visibility.Private => "Лише я",
        Visibility.Link => "За посиланням",
        Visibility.Public => "Публічний",
        _ => visibility.ToString()
    };

    public static string Of(ReviewGrade grade) => grade switch
    {
        ReviewGrade.Again => "Не пам'ятаю",
        ReviewGrade.Hard => "Важко",
        ReviewGrade.Good => "Добре",
        ReviewGrade.Easy => "Легко",
        _ => grade.ToString()
    };
}
