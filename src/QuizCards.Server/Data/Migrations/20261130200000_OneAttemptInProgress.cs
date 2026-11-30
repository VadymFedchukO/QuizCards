using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <summary>Не більше однієї незавершеної спроби тесту на користувача (захист від подвійного «Почати»).</summary>
    public partial class OneAttemptInProgress : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Дублі, які могли з'явитися раніше: лишаємо незавершеною найновішу спробу, решту закриваємо як прострочені.
            migrationBuilder.Sql("""
                UPDATE attempts a
                SET status = 'Expired', finished_at = a.started_at
                WHERE a.status = 'InProgress'
                  AND EXISTS (
                      SELECT 1 FROM attempts b
                      WHERE b.test_id = a.test_id AND b.user_id = a.user_id AND b.status = 'InProgress'
                        AND (b.started_at > a.started_at OR (b.started_at = a.started_at AND b.id > a.id)));
                """);

            migrationBuilder.CreateIndex(
                name: "ix_attempts_one_in_progress",
                table: "attempts",
                columns: new[] { "test_id", "user_id" },
                unique: true,
                filter: "status = 'InProgress'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_attempts_one_in_progress",
                table: "attempts");
        }
    }
}
