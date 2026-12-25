using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProjectTracker.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddProjectStars : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ProjectTrackerProjectStars",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    StarredAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectTrackerProjectStars", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectTrackerProjectStars_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerProjectStars_ProjectId",
                table: "ProjectTrackerProjectStars",
                column: "ProjectId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerProjectStars_TenantId_UserId_ProjectId",
                table: "ProjectTrackerProjectStars",
                columns: new[] { "TenantId", "UserId", "ProjectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerProjectStars_TenantId_UserId_StarredAt",
                table: "ProjectTrackerProjectStars",
                columns: new[] { "TenantId", "UserId", "StarredAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ProjectTrackerProjectStars");
        }
    }
}
