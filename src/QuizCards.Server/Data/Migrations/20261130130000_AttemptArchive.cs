using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <summary>Архів спроб: користувач може сховати проходження з історії й потім відновити його.</summary>
    public partial class AttemptArchive : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                table: "attempts",
                type: "timestamp with time zone",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "archived_at",
                table: "attempts");
        }
    }
}
