using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CrmModules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppNotifications",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Type = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Message = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    Link = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    IsRead = table.Column<bool>(type: "boolean", nullable: false),
                    DedupKey = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppNotifications", x => x.Id);
                    table.UniqueConstraint("AK_AppNotifications_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.ForeignKey(
                        name: "FK_AppNotifications_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Appointments",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    StartsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    EndsAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    Location = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Appointments", x => x.Id);
                    table.UniqueConstraint("AK_Appointments_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.ForeignKey(
                        name: "FK_Appointments_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Appointments_Customers_CustomerId_BusinessId",
                        columns: x => new { x.CustomerId, x.BusinessId },
                        principalTable: "Customers",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ConversationMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Direction = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Text = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ConversationMessages", x => x.Id);
                    table.UniqueConstraint("AK_ConversationMessages_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.ForeignKey(
                        name: "FK_ConversationMessages_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_ConversationMessages_Customers_CustomerId_BusinessId",
                        columns: x => new { x.CustomerId, x.BusinessId },
                        principalTable: "Customers",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ConversationMessages_Quotes_QuoteId_BusinessId",
                        columns: x => new { x.QuoteId, x.BusinessId },
                        principalTable: "Quotes",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "Leads",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Version = table.Column<Guid>(type: "uuid", nullable: false),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: false),
                    Title = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: false),
                    Stage = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    EstimatedValue = table.Column<decimal>(type: "numeric", nullable: true),
                    Source = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    Notes = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    LostReason = table.Column<string>(type: "character varying(2048)", maxLength: 2048, nullable: true),
                    NextAction = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: true),
                    NextActionDueAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    NextActionStatus = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    NextActionCompletedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    QuoteId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Leads", x => x.Id);
                    table.UniqueConstraint("AK_Leads_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.ForeignKey(
                        name: "FK_Leads_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_Leads_Customers_CustomerId_BusinessId",
                        columns: x => new { x.CustomerId, x.BusinessId },
                        principalTable: "Customers",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Leads_Quotes_QuoteId_BusinessId",
                        columns: x => new { x.QuoteId, x.BusinessId },
                        principalTable: "Quotes",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "LeadTaskHistory",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LeadId = table.Column<Guid>(type: "uuid", nullable: false),
                    Description = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    DueAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Outcome = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    OccurredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    BusinessId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LeadTaskHistory", x => x.Id);
                    table.UniqueConstraint("AK_LeadTaskHistory_Id_BusinessId", x => new { x.Id, x.BusinessId });
                    table.ForeignKey(
                        name: "FK_LeadTaskHistory_Businesses_BusinessId",
                        column: x => x.BusinessId,
                        principalTable: "Businesses",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_LeadTaskHistory_Leads_LeadId_BusinessId",
                        columns: x => new { x.LeadId, x.BusinessId },
                        principalTable: "Leads",
                        principalColumns: new[] { "Id", "BusinessId" },
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppNotifications_BusinessId_CreatedAt",
                table: "AppNotifications",
                columns: new[] { "BusinessId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_AppNotifications_BusinessId_DedupKey",
                table: "AppNotifications",
                columns: new[] { "BusinessId", "DedupKey" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppNotifications_BusinessId_IsRead",
                table: "AppNotifications",
                columns: new[] { "BusinessId", "IsRead" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_BusinessId_CreatedAt",
                table: "Appointments",
                columns: new[] { "BusinessId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_BusinessId_StartsAt",
                table: "Appointments",
                columns: new[] { "BusinessId", "StartsAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Appointments_CustomerId_BusinessId",
                table: "Appointments",
                columns: new[] { "CustomerId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMessages_BusinessId_CreatedAt",
                table: "ConversationMessages",
                columns: new[] { "BusinessId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMessages_BusinessId_CustomerId_OccurredAt",
                table: "ConversationMessages",
                columns: new[] { "BusinessId", "CustomerId", "OccurredAt" });

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMessages_CustomerId_BusinessId",
                table: "ConversationMessages",
                columns: new[] { "CustomerId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_ConversationMessages_QuoteId_BusinessId",
                table: "ConversationMessages",
                columns: new[] { "QuoteId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_Leads_BusinessId_CreatedAt",
                table: "Leads",
                columns: new[] { "BusinessId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_Leads_BusinessId_CustomerId",
                table: "Leads",
                columns: new[] { "BusinessId", "CustomerId" });

            migrationBuilder.CreateIndex(
                name: "IX_Leads_BusinessId_Stage",
                table: "Leads",
                columns: new[] { "BusinessId", "Stage" });

            migrationBuilder.CreateIndex(
                name: "IX_Leads_CustomerId_BusinessId",
                table: "Leads",
                columns: new[] { "CustomerId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_Leads_QuoteId_BusinessId",
                table: "Leads",
                columns: new[] { "QuoteId", "BusinessId" });

            migrationBuilder.CreateIndex(
                name: "IX_LeadTaskHistory_BusinessId_CreatedAt",
                table: "LeadTaskHistory",
                columns: new[] { "BusinessId", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LeadTaskHistory_LeadId_BusinessId",
                table: "LeadTaskHistory",
                columns: new[] { "LeadId", "BusinessId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppNotifications");

            migrationBuilder.DropTable(
                name: "Appointments");

            migrationBuilder.DropTable(
                name: "ConversationMessages");

            migrationBuilder.DropTable(
                name: "LeadTaskHistory");

            migrationBuilder.DropTable(
                name: "Leads");
        }
    }
}
