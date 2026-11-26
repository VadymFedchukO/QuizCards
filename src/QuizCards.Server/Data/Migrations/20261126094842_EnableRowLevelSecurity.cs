using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <summary>
    /// Вмикає захист на рівні рядків (RLS) для всіх таблиць.
    /// Політик немає, тому публічний API Supabase (ролі anon / authenticated) не може читати чи змінювати дані.
    /// Доступ до даних можливий лише через сервер застосунку, який перевіряє права користувача.
    /// </summary>
    public partial class EnableRowLevelSecurity : Migration
    {
        static readonly string[] Tables =
        {
            "profiles", "tests", "questions", "answer_options", "attempts",
            "attempt_answers", "decks", "cards", "card_progress", "saved_items", "\"__EFMigrationsHistory\""
        };

        protected override void Up(MigrationBuilder migrationBuilder)
        {
            foreach (var t in Tables)
                migrationBuilder.Sql($"ALTER TABLE {t} ENABLE ROW LEVEL SECURITY;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            foreach (var t in Tables)
                migrationBuilder.Sql($"ALTER TABLE {t} DISABLE ROW LEVEL SECURITY;");
        }
    }
}
