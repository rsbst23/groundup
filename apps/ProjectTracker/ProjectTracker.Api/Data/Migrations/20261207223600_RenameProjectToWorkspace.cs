using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProjectTracker.Api.Data.Migrations
{
    /// <summary>
    /// The sample's Project entity is now Workspace, the name of its scope level (GU-105). Renames the
    /// table, its key and its index in place, so existing rows and their ids (the workspace scope ids
    /// that memberships, roles and settings point at) are kept.
    /// </summary>
    public partial class RenameProjectToWorkspace : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameTable(name: "Projects", newName: "Workspaces");
            migrationBuilder.Sql("""ALTER TABLE "Workspaces" RENAME CONSTRAINT "PK_Projects" TO "PK_Workspaces";""");
            migrationBuilder.RenameIndex(name: "IX_Projects_TenantId", table: "Workspaces", newName: "IX_Workspaces_TenantId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.RenameIndex(name: "IX_Workspaces_TenantId", table: "Workspaces", newName: "IX_Projects_TenantId");
            migrationBuilder.Sql("""ALTER TABLE "Workspaces" RENAME CONSTRAINT "PK_Workspaces" TO "PK_Projects";""");
            migrationBuilder.RenameTable(name: "Workspaces", newName: "Projects");
        }
    }
}