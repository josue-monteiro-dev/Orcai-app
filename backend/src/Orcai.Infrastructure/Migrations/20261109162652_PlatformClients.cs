using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Orcai.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class PlatformClients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PlatformBusinessId",
                table: "Customers",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Customers_BusinessId_PlatformBusinessId",
                table: "Customers",
                columns: new[] { "BusinessId", "PlatformBusinessId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Customers_BusinessId_PlatformBusinessId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "PlatformBusinessId",
                table: "Customers");
        }
    }
}
