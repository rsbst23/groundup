using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Auth.Data.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class EnterpriseSignIn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuthUsers_ExternalUserId",
                table: "AuthUsers");

            migrationBuilder.AddColumn<string>(
                name: "IdentityProviderAlias",
                table: "AuthTenants",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "JoinPolicy",
                table: "AuthTenants",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<DateTime>(
                name: "RegistrationClosedAt",
                table: "AuthTenants",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuthUsers_RealmName_ExternalUserId",
                table: "AuthUsers",
                columns: new[] { "RealmName", "ExternalUserId" },
                unique: true,
                filter: "\"ExternalUserId\" IS NOT NULL")
                .Annotation("Npgsql:NullsDistinct", false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuthUsers_RealmName_ExternalUserId",
                table: "AuthUsers");

            migrationBuilder.DropColumn(
                name: "IdentityProviderAlias",
                table: "AuthTenants");

            migrationBuilder.DropColumn(
                name: "JoinPolicy",
                table: "AuthTenants");

            migrationBuilder.DropColumn(
                name: "RegistrationClosedAt",
                table: "AuthTenants");

            migrationBuilder.CreateIndex(
                name: "IX_AuthUsers_ExternalUserId",
                table: "AuthUsers",
                column: "ExternalUserId",
                unique: true,
                filter: "\"ExternalUserId\" IS NOT NULL");
        }
    }
}
