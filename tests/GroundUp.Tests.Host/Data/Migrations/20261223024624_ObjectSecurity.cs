using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Tests.Host.Data.Migrations
{
    /// <inheritdoc />
    public partial class ObjectSecurity : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Documents",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    FolderId = table.Column<Guid>(type: "uuid", nullable: true),
                    Title = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Documents", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Folders",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    TeamId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Folders", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HostAccessGrants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemType = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HostAccessGrants", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "HostEffectiveGrants",
                columns: table => new
                {
                    ItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    PairKey = table.Column<Guid>(type: "uuid", nullable: false),
                    PolicyId = table.Column<Guid>(type: "uuid", nullable: false),
                    SourceItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HostEffectiveGrants", x => new { x.ItemId, x.PairKey, x.PolicyId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Documents_FolderId",
                table: "Documents",
                column: "FolderId");

            migrationBuilder.CreateIndex(
                name: "IX_Documents_TenantId_TeamId",
                table: "Documents",
                columns: new[] { "TenantId", "TeamId" });

            migrationBuilder.CreateIndex(
                name: "IX_Folders_TeamId_ParentId",
                table: "Folders",
                columns: new[] { "TeamId", "ParentId" });

            migrationBuilder.CreateIndex(
                name: "IX_HostAccessGrants_ItemType_ItemId_RoleId_PolicyId",
                table: "HostAccessGrants",
                columns: new[] { "ItemType", "ItemId", "RoleId", "PolicyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_HostAccessGrants_PolicyId",
                table: "HostAccessGrants",
                column: "PolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_HostAccessGrants_RoleId",
                table: "HostAccessGrants",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_HostAccessGrants_TenantId_ScopeId",
                table: "HostAccessGrants",
                columns: new[] { "TenantId", "ScopeId" });

            migrationBuilder.CreateIndex(
                name: "IX_HostEffectiveGrants_PairKey_PolicyId_ItemId",
                table: "HostEffectiveGrants",
                columns: new[] { "PairKey", "PolicyId", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_HostEffectiveGrants_ScopeId",
                table: "HostEffectiveGrants",
                column: "ScopeId");

            migrationBuilder.CreateIndex(
                name: "IX_HostEffectiveGrants_SourceItemId",
                table: "HostEffectiveGrants",
                column: "SourceItemId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Documents");

            migrationBuilder.DropTable(
                name: "Folders");

            migrationBuilder.DropTable(
                name: "HostAccessGrants");

            migrationBuilder.DropTable(
                name: "HostEffectiveGrants");
        }
    }
}
