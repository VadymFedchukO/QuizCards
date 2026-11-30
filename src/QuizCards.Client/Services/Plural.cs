namespace QuizCards.Client.Services;

/// <summary>Українські форми множини: «1 учасник», «3 учасники», «5 учасників».</summary>
public static class Plural
{
    public static string Of(int n, string one, string few, string many)
    {
        int last = n % 10, lastTwo = n % 100;
        var form = last == 1 && lastTwo != 11 ? one
            : last >= 2 && last <= 4 && (lastTwo < 12 || lastTwo > 14) ? few
            : many;
        return $"{n} {form}";
    }

    public static string Members(int n) => Of(n, "учасник", "учасники", "учасників");
    public static string Tests(int n) => Of(n, "тест", "тести", "тестів");
    public static string Decks(int n) => Of(n, "набір карток", "набори карток", "наборів карток");
    public static string Attempts(int n) => Of(n, "спроба", "спроби", "спроб");
}
