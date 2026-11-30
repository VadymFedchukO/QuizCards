using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace QuizCards.Server.Data;

public static class DbExtensions
{
    /// <summary>
    /// Зберігає новий запис. Якщо такий самий запис щойно створив паралельний запит
    /// (подвійний клік, дві вкладки) і база відхилила дубль за унікальним ключем,
    /// повертає false замість помилки 500 — запис уже існує, отже результат той самий.
    /// </summary>
    public static async Task<bool> TrySaveNewAsync(this DbContext db)
    {
        try
        {
            await db.SaveChangesAsync();
            return true;
        }
        catch (DbUpdateException e) when (IsUniqueViolation(e))
        {
            db.ChangeTracker.Clear(); // забуваємо відхилений запис, щоб не зберігати його повторно
            return false;
        }
    }

    public static bool IsUniqueViolation(DbUpdateException e) =>
        e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
