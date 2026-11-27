using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace QuizCards.Server.Services;

/// <summary>
/// Зашифрована (зворотно) копія пароля «Приватного» тесту — щоб автор міг подивитися пароль на сторінці тесту.
/// Перевірка пароля учасників як і раніше йде через хеш (PasswordHash).
/// </summary>
public class TestPasswordVault(IDataProtectionProvider provider)
{
    readonly IDataProtector protector = provider.CreateProtector("QuizCards.TestPassword.v1");

    public string Protect(string password) => protector.Protect(password);

    /// <summary>null — копії немає або ключі шифрування змінились (тоді пароль треба задати знову).</summary>
    public string? TryUnprotect(string? encrypted)
    {
        if (string.IsNullOrEmpty(encrypted)) return null;
        try { return protector.Unprotect(encrypted); }
        catch (CryptographicException) { return null; }
    }
}
