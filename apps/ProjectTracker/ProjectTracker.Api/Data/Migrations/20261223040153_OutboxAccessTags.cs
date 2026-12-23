using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProjectTracker.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class OutboxAccessTags : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AccessKey",
                table: "ProjectTrackerOutboxEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "AccessScopeId",
                table: "ProjectTrackerOutboxEvents",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerOutboxEvents_TenantId_RecordType_AccessScopeId",
                table: "ProjectTrackerOutboxEvents",
                columns: new[] { "TenantId", "RecordType", "AccessScopeId" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_ProjectTrackerOutboxEvents_TenantId_RecordType_AccessScopeId",
                table: "ProjectTrackerOutboxEvents");

            migrationBuilder.DropColumn(
                name: "AccessKey",
                table: "ProjectTrackerOutboxEvents");

            migrationBuilder.DropColumn(
                name: "AccessScopeId",
                table: "ProjectTrackerOutboxEvents");
        }
    }
}
