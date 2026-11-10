using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AgentPlanPrice : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Code",
                keyValue: "agent",
                column: "MonthlyPrice",
                value: 79.90m);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Code",
                keyValue: "agent",
                column: "MonthlyPrice",
                value: 59.90m);
        }
    }
}
