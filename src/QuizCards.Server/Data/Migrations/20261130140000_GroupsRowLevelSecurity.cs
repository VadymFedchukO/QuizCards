using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <summary>Як і для інших таблиць: до груп доступ лише через сервер застосунку (RLS без політик).</summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261130140000_GroupsRowLevelSecurity")]
    public partial class GroupsRowLevelSecurity : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE groups ENABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("ALTER TABLE group_members ENABLE ROW LEVEL SECURITY;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE group_members DISABLE ROW LEVEL SECURITY;");
            migrationBuilder.Sql("ALTER TABLE groups DISABLE ROW LEVEL SECURITY;");
        }
    }
}
