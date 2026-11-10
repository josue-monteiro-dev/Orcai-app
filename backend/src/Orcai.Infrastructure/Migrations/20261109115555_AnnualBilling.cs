using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AnnualBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "AnnualDiscountPercent",
                table: "Plans",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "Months",
                table: "BillingCheckouts",
                type: "integer",
                nullable: false,
                defaultValue: 1);

            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Code",
                keyValue: "agent",
                column: "AnnualDiscountPercent",
                value: 10);

            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Code",
                keyValue: "essential",
                column: "AnnualDiscountPercent",
                value: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "AnnualDiscountPercent",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "Months",
                table: "BillingCheckouts");
        }
    }
}
