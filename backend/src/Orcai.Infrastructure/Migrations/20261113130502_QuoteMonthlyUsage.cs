using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class QuoteMonthlyUsage : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "QuoteMonthlyUsages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Month = table.Column<DateOnly>(type: "date", nullable: false),
                    Created = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_QuoteMonthlyUsages", x => x.Id);
                    table.UniqueConstraint("AK_QuoteMonthlyUsages_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.ForeignKey(
                        name: "FK_QuoteMonthlyUsages_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_QuoteMonthlyUsages_BusinessId_CreatedAt",
                table: "QuoteMonthlyUsages",
                columns: new[] { "BusinessId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_QuoteMonthlyUsages_BusinessId_Month",
                table: "QuoteMonthlyUsages",
                columns: new[] { "BusinessId", "Month" },
                unique: true);

            // Starts the history from the quotes that still exist, per month in Brasília. Drafts deleted before this
            // migration are gone and cannot be counted.
            migrationBuilder.Sql("""
                insert into "QuoteMonthlyUsages" ("Id", "BusinessId", "Month", "Created", "CreatedAt")
                select gen_random_uuid(), "BusinessId",
                       date_trunc('month', "CreatedAt" at time zone 'America/Sao_Paulo')::date,
                       count(*), now()
                from "Quotes"
                group by 2, 3;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "QuoteMonthlyUsages");
        }
    }
}
