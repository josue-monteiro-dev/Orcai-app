using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PlanTiersAndSemiannual : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "MonthlyQuotes",
                table: "Plans",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<int>(
                name: "SemiannualDiscountPercent",
                table: "Plans",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Code",
                keyValue: "agent",
                columns: new[] { "AnnualDiscountPercent", "MonthlyQuotes", "SemiannualDiscountPercent", "SortOrder" },
                values: new object[] { 18, 0, 12, 3 });

            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Code",
                keyValue: "essential",
                columns: new[] { "AnnualDiscountPercent", "Description", "MonthlyAiMessages", "MonthlyQuotes", "Name", "SemiannualDiscountPercent" },
                values: new object[] { 18, "Para quem envia poucos orçamentos por mês: até 15 orçamentos, com a IA escrevendo a mensagem de envio.", 20, 15, "Básico", 12 });

            migrationBuilder.InsertData(
                table: "Plans",
                columns: new[] { "Code", "AgentModelId", "AnnualDiscountPercent", "Badge", "Description", "IncludesAgent", "IsActive", "MessageModelId", "MonthlyAgentConversations", "MonthlyAiMessages", "MonthlyPrice", "MonthlyQuotes", "MonthlyWhatsAppMessages", "Name", "SemiannualDiscountPercent", "SortOrder", "UpdatedAt" },
                values: new object[] { "professional", null, 18, "Mais escolhido", "Para quem envia mais de 15 orçamentos por mês: orçamentos ilimitados e mais mensagens escritas pela IA.", false, true, new Guid("6f0f7d2a-3c61-4a0e-9c55-0a1b7e2d4c01"), 0, 100, 44.90m, 0, 0, "Profissional", 12, 2, new DateTime(2026, 11, 4, 0, 0, 0, 0, DateTimeKind.Utc) });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Plans",
                keyColumn: "Code",
                keyValue: "professional");

            migrationBuilder.DropColumn(
                name: "MonthlyQuotes",
                table: "Plans");

            migrationBuilder.DropColumn(
                name: "SemiannualDiscountPercent",
                table: "Plans");

            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Code",
                keyValue: "agent",
                columns: new[] { "AnnualDiscountPercent", "SortOrder" },
                values: new object[] { 10, 2 });

            migrationBuilder.UpdateData(
                table: "Plans",
                keyColumn: "Code",
                keyValue: "essential",
                columns: new[] { "AnnualDiscountPercent", "Description", "MonthlyAiMessages", "Name" },
                values: new object[] { 0, "A IA escreve a mensagem do orçamento; você revisa, copia e envia.", 50, "Essencial" });
        }
    }
}
