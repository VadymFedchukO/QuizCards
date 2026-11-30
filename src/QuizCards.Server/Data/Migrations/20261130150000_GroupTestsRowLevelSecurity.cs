using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <summary>Як і для інших таблиць: до тестів груп доступ лише через сервер застосунку (RLS без політик).</summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261130150000_GroupTestsRowLevelSecurity")]
    public partial class GroupTestsRowLevelSecurity : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE group_tests ENABLE ROW LEVEL SECURITY;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE group_tests DISABLE ROW LEVEL SECURITY;");
        }
    }
}
