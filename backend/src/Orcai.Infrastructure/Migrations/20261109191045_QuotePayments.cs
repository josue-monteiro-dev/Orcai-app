using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class QuotePayments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "PaymentFeePercent",
                table: "PlatformSettings",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<DateTime>(
                name: "CheckoutCreatedAt",
                table: "Charges",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "CheckoutUrl",
                table: "Charges",
                type: "character varying(300)",
                maxLength: 300,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProviderCheckoutId",
                table: "Charges",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProviderPaymentId",
                table: "Charges",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PaymentAccounts",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProviderAccountId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    WalletId = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    ApiKey = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CheckedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PaymentAccounts", x => x.Id);
                    table.UniqueConstraint("AK_PaymentAccounts_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.ForeignKey(
                        name: "FK_PaymentAccounts_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.UpdateData(
                table: "PlatformSettings",
                keyColumn: "Id",
                keyValue: 1,
                column: "PaymentFeePercent",
                value: 0m);

            migrationBuilder.CreateIndex(
                name: "IX_Charges_ProviderCheckoutId",
                table: "Charges",
                column: "ProviderCheckoutId");

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAccounts_BusinessId",
                table: "PaymentAccounts",
                column: "BusinessId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PaymentAccounts_BusinessId_CreatedAt",
                table: "PaymentAccounts",
                columns: new[] { "BusinessId", "CreatedAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PaymentAccounts");

            migrationBuilder.DropIndex(
                name: "IX_Charges_ProviderCheckoutId",
                table: "Charges");

            migrationBuilder.DropColumn(
                name: "PaymentFeePercent",
                table: "PlatformSettings");

            migrationBuilder.DropColumn(
                name: "CheckoutCreatedAt",
                table: "Charges");

            migrationBuilder.DropColumn(
                name: "CheckoutUrl",
                table: "Charges");

            migrationBuilder.DropColumn(
                name: "ProviderCheckoutId",
                table: "Charges");

            migrationBuilder.DropColumn(
                name: "ProviderPaymentId",
                table: "Charges");
        }
    }
}
