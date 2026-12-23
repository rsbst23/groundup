using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Tests.Host.Data.Migrations
{
    /// <inheritdoc />
    public partial class OutboxAccessTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AccessKey",
                table: "HostOutboxEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AccessScopeId",
                table: "HostOutboxEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_HostOutboxEvents_TenantId_RecordType_AccessScopeId",
                table: "HostOutboxEvents",
                columns: new[] { "TenantId", "RecordType", "AccessScopeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_HostOutboxEvents_TenantId_RecordType_AccessScopeId",
                table: "HostOutboxEvents");

            migrationBuilder.DropColumn(
                name: "AccessKey",
                table: "HostOutboxEvents");

            migrationBuilder.DropColumn(
                name: "AccessScopeId",
                table: "HostOutboxEvents");
        }
    }
}
