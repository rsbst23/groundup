using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Auth.Data.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class AddPolicyPermissionEffect : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // GU-103: Allow (0) or Deny (1). Every existing link becomes Allow, so nothing changes meaning.
            migrationBuilder.AddColumn<int>(
                name: "Effect",
                table: "AuthPolicyPermissions",
                type: "integer",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Effect",
                table: "AuthPolicyPermissions");
        }
    }
}
