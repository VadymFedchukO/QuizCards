using System;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <summary>Набори флешкарток, надані групам. Доступ лише через сервер застосунку (RLS без політик).</summary>
    [DbContext(typeof(AppDbContext))]
    [Migration("20261130190000_GroupDecks")]
    public partial class GroupDecks : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "group_decks",
                columns: table => new
                {
                    group_id = table.Column<Guid>(type: "uuid", nullable: false),
                    deck_id = table.Column<Guid>(type: "uuid", nullable: false),
                    added_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_group_decks", x => new { x.group_id, x.deck_id });
                    table.ForeignKey(
                        name: "fk_group_decks_groups_group_id",
                        column: x => x.group_id,
                        principalTable: "groups",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_group_decks_profiles_added_by_id",
                        column: x => x.added_by_id,
                        principalTable: "profiles",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_group_decks_decks_deck_id",
                        column: x => x.deck_id,
                        principalTable: "decks",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_group_decks_added_by_id",
                table: "group_decks",
                column: "added_by_id");

            migrationBuilder.CreateIndex(
                name: "ix_group_decks_deck_id",
                table: "group_decks",
                column: "deck_id");

            migrationBuilder.Sql("ALTER TABLE group_decks ENABLE ROW LEVEL SECURITY;");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "group_decks");
        }
    }
}
