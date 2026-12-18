using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Auth.Data.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class UsersInRealms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RealmName",
                table: "AuthUsers",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "ProvisioningStartedAt",
                table: "AuthTenants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "Kind",
                table: "AuthInvitations",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.CreateIndex(
                name: "IX_AuthTenants_ProvisioningStartedAt",
                table: "AuthTenants",
                column: "ProvisioningStartedAt",
                filter: "\"ProvisioningStartedAt\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_AuthInvitations_TenantId_FirstAdmin",
                table: "AuthInvitations",
                column: "TenantId",
                unique: true,
                filter: "\"Kind\" = 1 AND \"Status\" IN (0, 1) AND NOT \"IsDeleted\"");

            // Lookups by email search one realm (GU-69). EF cannot model expression indexes.
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ""IX_AuthUsers_Email_Lower"";");
            migrationBuilder.Sql(@"CREATE INDEX ""IX_AuthUsers_RealmName_Email_Lower"" ON ""AuthUsers"" (""RealmName"", lower(""Email""));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ""IX_AuthUsers_RealmName_Email_Lower"";");
            migrationBuilder.Sql(@"CREATE INDEX ""IX_AuthUsers_Email_Lower"" ON ""AuthUsers"" (lower(""Email""));");

            migrationBuilder.DropIndex(
                name: "IX_AuthTenants_ProvisioningStartedAt",
                table: "AuthTenants");

            migrationBuilder.DropIndex(
                name: "IX_AuthInvitations_TenantId_FirstAdmin",
                table: "AuthInvitations");

            migrationBuilder.DropColumn(
                name: "RealmName",
                table: "AuthUsers");

            migrationBuilder.DropColumn(
                name: "ProvisioningStartedAt",
                table: "AuthTenants");

            migrationBuilder.DropColumn(
                name: "Kind",
                table: "AuthInvitations");
        }
    }
}
