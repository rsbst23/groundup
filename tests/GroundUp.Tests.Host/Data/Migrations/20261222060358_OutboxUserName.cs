using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Tests.Host.Data.Migrations
{
    /// <inheritdoc />
    public partial class OutboxUserName : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "UserName",
                table: "HostOutboxEvents",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "UserName",
                table: "HostOutboxEvents");
        }
    }
}
