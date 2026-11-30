using QuizCards.Shared;

namespace QuizCards.Client.Services;

/// <summary>Українські форми множини: «1 учасник», «3 учасники», «5 учасників».</summary>
public static class Plural
{
    /// <summary>Англійською — «1 participant / 5 participants» (див. L.P).</summary>
    public static string Of(int n, string one, string few, string many) => L.P(n, one, few, many);

    public static string Members(int n) => Of(n, "учасник", "учасники", "учасників");
    public static string Tests(int n) => Of(n, "тест", "тести", "тестів");
    public static string Decks(int n) => Of(n, "набір карток", "набори карток", "наборів карток");
    public static string Attempts(int n) => Of(n, "спроба", "спроби", "спроб");
}
