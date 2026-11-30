using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace QuizCards.Server.Data.Migrations
{
    /// <inheritdoc />
    public partial class ProfilePublicId : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "public_id",
                table: "profiles",
                type: "character varying(6)",
                maxLength: 6,
                nullable: false,
                defaultValue: "");

            // Наявним користувачам видаємо унікальні 6-символьні ID (той самий алфавіт, що й Queries.NewAccessCode).
            migrationBuilder.Sql("""
                DO $$
                DECLARE
                    r record;
                    code text;
                    alphabet constant text := 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
                BEGIN
                    FOR r IN SELECT id FROM profiles WHERE public_id = '' LOOP
                        LOOP
                            code := '';
                            FOR i IN 1..6 LOOP
                                code := code || substr(alphabet, 1 + floor(random() * length(alphabet))::int, 1);
                            END LOOP;
                            EXIT WHEN NOT EXISTS (SELECT 1 FROM profiles WHERE public_id = code);
                        END LOOP;
                        UPDATE profiles SET public_id = code WHERE id = r.id;
                    END LOOP;
                END $$;
                """);

            migrationBuilder.CreateIndex(
                name: "ix_profiles_public_id",
                table: "profiles",
                column: "public_id",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_profiles_public_id",
                table: "profiles");

            migrationBuilder.DropColumn(
                name: "public_id",
                table: "profiles");
        }
    }
}
