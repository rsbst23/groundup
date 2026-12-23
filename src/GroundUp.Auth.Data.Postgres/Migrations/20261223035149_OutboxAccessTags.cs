using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Auth.Data.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class OutboxAccessTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AccessKey",
                table: "AuthOutboxEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AccessScopeId",
                table: "AuthOutboxEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuthOutboxEvents_TenantId_RecordType_AccessScopeId",
                table: "AuthOutboxEvents",
                columns: new[] { "TenantId", "RecordType", "AccessScopeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuthOutboxEvents_TenantId_RecordType_AccessScopeId",
                table: "AuthOutboxEvents");

            migrationBuilder.DropColumn(
                name: "AccessKey",
                table: "AuthOutboxEvents");

            migrationBuilder.DropColumn(
                name: "AccessScopeId",
                table: "AuthOutboxEvents");
        }
    }
}
