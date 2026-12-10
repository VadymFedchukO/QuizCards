using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class TeacherStudentRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "role",
                table: "profiles",
                type: "text",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "group_grades",
                columns: table => new
                {
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    test_id = table.Column<Guid>(type: "uuid", nullable: false),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false),
                    grade = table.Column<int>(type: "integer", nullable: true),
                    comment = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_group_grades", x => new { x.group_id, x.test_id, x.user_id });
                    table.CheckConstraint("ck_group_grades_grade", "grade IS NULL OR grade BETWEEN 1 AND 12");
                    table.ForeignKey(
                        name: "fk_group_grades_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_group_grades_profiles_user_id",
                        column: x => x.user_id,
                        principalTable: "profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_group_grades_tests_test_id",
                        column: x => x.test_id,
                        principalTable: "tests",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_group_grades_test_id",
                table: "group_grades",
                column: "test_id");

            migrationBuilder.CreateIndex(
                name: "ix_group_grades_user_id",
                table: "group_grades",
                column: "user_id");

            // Доступ до оцінок — лише через сервер застосунку (RLS без політик).
            migrationBuilder.Sql("ALTER TABLE group_grades ENABLE ROW LEVEL SECURITY;");

            // Наявні користувачі: хто вже створював групи або публікував матеріали — викладач, решта — учні.
            migrationBuilder.Sql("""
                UPDATE profiles p SET role = CASE
                    WHEN EXISTS (SELECT 1 FROM groups g WHERE g.owner_id = p.id)
                      OR EXISTS (SELECT 1 FROM tests t WHERE t.author_id = p.id AND t.visibility = 'Public')
                      OR EXISTS (SELECT 1 FROM decks d WHERE d.author_id = p.id AND d.visibility = 'Public')
                    THEN 'Teacher' ELSE 'Student' END
                WHERE p.role IS NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "group_grades");

            migrationBuilder.DropColumn(
                name: "role",
                table: "profiles");
        }
    }
}
