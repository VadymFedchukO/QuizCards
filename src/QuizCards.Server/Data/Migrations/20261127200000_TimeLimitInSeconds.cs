using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <summary>Обмеження часу тепер зберігається в секундах (для вибору год:хв:сек).</summary>
    public partial class TimeLimitInSeconds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameColumn(
                name: "time_limit_minutes",
                table: "tests",
                newName: "time_limit_seconds");

            migrationBuilder.Sql("UPDATE tests SET time_limit_seconds = time_limit_seconds * 60 WHERE time_limit_seconds IS NOT NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE tests SET time_limit_seconds = GREATEST(1, CEIL(time_limit_seconds / 60.0)) WHERE time_limit_seconds IS NOT NULL;");

            migrationBuilder.RenameColumn(
                name: "time_limit_seconds",
                table: "tests",
                newName: "time_limit_minutes");
        }
    }
}
