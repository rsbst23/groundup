using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Audit.Data.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class AccessTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AccessKey",
                table: "AuditEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AccessScopeId",
                table: "AuditEntries",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuditEntries_TenantId_RecordType_AccessScopeId",
                table: "AuditEntries",
                columns: new[] { "TenantId", "RecordType", "AccessScopeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_AuditEntries_TenantId_RecordType_AccessScopeId",
                table: "AuditEntries");

            migrationBuilder.DropColumn(
                name: "AccessKey",
                table: "AuditEntries");

            migrationBuilder.DropColumn(
                name: "AccessScopeId",
                table: "AuditEntries");
        }
    }
}
