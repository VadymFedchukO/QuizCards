using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class TestPasswordEncrypted : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "password_encrypted",
                table: "tests",
                type: "text",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "password_encrypted",
                table: "tests");
        }
    }
}
