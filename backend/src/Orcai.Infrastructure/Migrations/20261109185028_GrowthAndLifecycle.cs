using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class GrowthAndLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "BonusUntil",
                table: "Businesses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ReferralCode",
                table: "Businesses",
                type: "character varying(12)",
                maxLength: 12,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ReferralRewardedAt",
                table: "Businesses",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "ReferredByBusinessId",
                table: "Businesses",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Segment",
                table: "Businesses",
                type: "character varying(30)",
                maxLength: 30,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "BusinessEmails",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusinessEmails", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BusinessEmails_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_ReferralCode",
                table: "Businesses",
                column: "ReferralCode",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Businesses_ReferredByBusinessId",
                table: "Businesses",
                column: "ReferredByBusinessId");

            migrationBuilder.CreateIndex(
                name: "IX_BusinessEmails_BusinessId_Kind",
                table: "BusinessEmails",
                columns: new[] { "BusinessId", "Kind" },
                unique: true);
        
            // Businesses created before referrals get their code now, so every quote they send already invites.
            migrationBuilder.Sql("UPDATE \"Businesses\" SET \"ReferralCode\" = upper(substr(md5(random()::text || \"Id\"::text), 1, 8)) WHERE \"ReferralCode\" IS NULL;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BusinessEmails");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_ReferralCode",
                table: "Businesses");

            migrationBuilder.DropIndex(
                name: "IX_Businesses_ReferredByBusinessId",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "BonusUntil",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "ReferralCode",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "ReferralRewardedAt",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "ReferredByBusinessId",
                table: "Businesses");

            migrationBuilder.DropColumn(
                name: "Segment",
                table: "Businesses");
        }
    }
}
