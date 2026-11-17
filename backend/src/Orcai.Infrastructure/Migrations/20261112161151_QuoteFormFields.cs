using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class QuoteFormFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "DeliveryDays",
                table: "Quotes",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HideItemPrices",
                table: "Quotes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "InternalNotes",
                table: "Quotes",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "Shipping",
                table: "Quotes",
                type: "numeric(18,2)",
                precision: 18,
                scale: 2,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "Terms",
                table: "Quotes",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Title",
                table: "Quotes",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DeliveryDays",
                table: "Quotes");

            migrationBuilder.DropColumn(
                name: "HideItemPrices",
                table: "Quotes");

            migrationBuilder.DropColumn(
                name: "InternalNotes",
                table: "Quotes");

            migrationBuilder.DropColumn(
                name: "Shipping",
                table: "Quotes");

            migrationBuilder.DropColumn(
                name: "Terms",
                table: "Quotes");

            migrationBuilder.DropColumn(
                name: "Title",
                table: "Quotes");
        }
    }
}
