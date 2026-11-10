using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AiPlansWhatsApp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "Text",
                table: "ConversationMessages",
                type: "character varying(4096)",
                maxLength: 4096,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(2048)",
                oldMaxLength: 2048);

            migrationBuilder.AddColumn<int>(
                name: "AgentAttempts",
                table: "ConversationMessages",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "AgentRetryAt",
                table: "ConversationMessages",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "AgentStatus",
                table: "ConversationMessages",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "None");

            migrationBuilder.AddColumn<string>(
                name: "ExternalId",
                table: "ConversationMessages",
                type: "character varying(256)",
                maxLength: 256,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsAgent",
                table: "ConversationMessages",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "PreparedReply",
                table: "ConversationMessages",
                type: "character varying(4096)",
                maxLength: 4096,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Plan",
                table: "Businesses",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Essential");

            migrationBuilder.CreateTable(
                name: "AiUsageRecords",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Feature = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Model = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    InputTokens = table.Column<int>(type: "integer", nullable: false),
                    CachedInputTokens = table.Column<int>(type: "integer", nullable: false),
                    OutputTokens = table.Column<int>(type: "integer", nullable: false),
                    EstimatedCostUsd = table.Column<decimal>(type: "numeric(18,6)", precision: 18, scale: 6, nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AiUsageRecords", x => x.Id);
                    table.UniqueConstraint("AK_AiUsageRecords_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.ForeignKey(
                        name: "FK_AiUsageRecords_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ConversationStates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    WaId = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: true),
                    AgentPaused = table.Column<bool>(type: "boolean", nullable: false),
                    PauseReason = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    LastInboundAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LeaseUntil = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConversationStates", x => x.Id);
                    table.UniqueConstraint("AK_ConversationStates_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.ForeignKey(
                        name: "FK_ConversationStates_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConversationStates_Customers_CustomerId_BusinessId",
                        columns: x => new { x.CustomerId, x.BusinessId },
                        principalTable: "Customers",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WhatsAppConnections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PhoneNumberId = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    DisplayPhone = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    EncryptedToken = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    AgentEnabled = table.Column<bool>(type: "boolean", nullable: false),
                    AgentInstructions = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WhatsAppConnections", x => x.Id);
                    table.UniqueConstraint("AK_WhatsAppConnections_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.ForeignKey(
                        name: "FK_WhatsAppConnections_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMessages_AgentStatus",
                table: "ConversationMessages",
                column: "AgentStatus");

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMessages_BusinessId_ExternalId",
                table: "ConversationMessages",
                columns: new[] { "BusinessId", "ExternalId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AiUsageRecords_BusinessId_CreatedAt",
                table: "AiUsageRecords",
                columns: new[] { "BusinessId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AiUsageRecords_BusinessId_Feature_CreatedAt",
                table: "AiUsageRecords",
                columns: new[] { "BusinessId", "Feature", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ConversationStates_BusinessId_CreatedAt",
                table: "ConversationStates",
                columns: new[] { "BusinessId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ConversationStates_BusinessId_CustomerId",
                table: "ConversationStates",
                columns: new[] { "BusinessId", "CustomerId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ConversationStates_CustomerId_BusinessId",
                table: "ConversationStates",
                columns: new[] { "CustomerId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppConnections_BusinessId",
                table: "WhatsAppConnections",
                column: "BusinessId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppConnections_BusinessId_CreatedAt",
                table: "WhatsAppConnections",
                columns: new[] { "BusinessId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_WhatsAppConnections_PhoneNumberId",
                table: "WhatsAppConnections",
                column: "PhoneNumberId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AiUsageRecords");

            migrationBuilder.DropTable(
                name: "ConversationStates");

            migrationBuilder.DropTable(
                name: "WhatsAppConnections");

            migrationBuilder.DropIndex(
                name: "IX_ConversationMessages_AgentStatus",
                table: "ConversationMessages");

            migrationBuilder.DropIndex(
                name: "IX_ConversationMessages_BusinessId_ExternalId",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "AgentAttempts",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "AgentRetryAt",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "AgentStatus",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "ExternalId",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "IsAgent",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "PreparedReply",
                table: "ConversationMessages");

            migrationBuilder.DropColumn(
                name: "Plan",
                table: "Businesses");

            migrationBuilder.AlterColumn<string>(
                name: "Text",
                table: "ConversationMessages",
                type: "character varying(2048)",
                maxLength: 2048,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(4096)",
                oldMaxLength: 4096);
        }
    }
}
