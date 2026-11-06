using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AdminUser : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsAdmin",
                table: "Users",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                DO $$
                DECLARE admin_id uuid;
                BEGIN
                    SELECT "Id" INTO admin_id FROM "Users" WHERE "Email" = 'eaglejosue@gmail.com';
                    IF admin_id IS NULL THEN
                        admin_id := gen_random_uuid();
                        INSERT INTO "Users" ("Id", "CreatedAt", "Name", "Email", "PasswordHash", "GoogleSubject", "IsAdmin")
                        VALUES (admin_id, NOW(), 'Eagle Josue', 'eaglejosue@gmail.com', '', NULL, TRUE);
                        INSERT INTO "Businesses" ("Id", "CreatedAt", "OwnerId", "Name", "Email", "NextQuoteNumber")
                        VALUES (gen_random_uuid(), NOW(), admin_id, 'Orcai', 'eaglejosue@gmail.com', 1);
                    ELSE
                        UPDATE "Users" SET "IsAdmin" = TRUE WHERE "Id" = admin_id;
                    END IF;
                END $$;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "IsAdmin",
                table: "Users");
        }
    }
}
