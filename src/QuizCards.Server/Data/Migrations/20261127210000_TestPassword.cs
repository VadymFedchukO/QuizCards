using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class TestPassword : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "password_hash",
                table: "tests",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "test_accesses",
                columns: table => new
                {
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    test_id = table.Column<Guid>(type: "uuid", nullable: false),
                    granted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_test_accesses", x => new { x.user_id, x.test_id });
                    table.ForeignKey(
                        name: "fk_test_accesses_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_test_accesses_tests_test_id",
                        column: x => x.test_id,
                        principalTable: "tests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_test_accesses_test_id",
                table: "test_accesses",
                column: "test_id");

            // Як і для інших таблиць: доступ лише через сервер застосунку.
            migrationBuilder.Sql("ALTER TABLE test_accesses ENABLE ROW LEVEL SECURITY;");

            // Тести «За посиланням» стають «Приватними». Поки автор не задасть пароль, вони відкриваються без нього.
            migrationBuilder.Sql("UPDATE tests SET visibility = 'Password' WHERE visibility = 'Link';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE tests SET visibility = 'Link' WHERE visibility = 'Password';");

            migrationBuilder.DropTable(
                name: "test_accesses");

            migrationBuilder.DropColumn(
                name: "password_hash",
                table: "tests");
        }
    }
}
