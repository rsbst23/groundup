using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Tests.Host.Data.Migrations
{
    /// <inheritdoc />
    public partial class TeamKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Key",
                table: "Teams",
                type: "character varying(10)",
                maxLength: 10,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_Teams_TenantId_Key",
                table: "Teams",
                columns: new[] { "TenantId", "Key" },
                unique: true,
                filter: "\"Key\" IS NOT NULL");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Teams_TenantId_Key",
                table: "Teams");

            migrationBuilder.DropColumn(
                name: "Key",
                table: "Teams");
        }
    }
}
