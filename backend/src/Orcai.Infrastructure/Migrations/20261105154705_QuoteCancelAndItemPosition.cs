using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class QuoteCancelAndItemPosition : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "Position",
                table: "QuoteItems",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            // Keeps the order existing quotes already show.
            migrationBuilder.Sql("""
                UPDATE "QuoteItems" AS item SET "Position" = ranked.position
                FROM (SELECT "Id", ROW_NUMBER() OVER (PARTITION BY "QuoteId" ORDER BY "CreatedAt", "Id") - 1 AS position FROM "QuoteItems") AS ranked
                WHERE item."Id" = ranked."Id";
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Position",
                table: "QuoteItems");
        }
    }
}
