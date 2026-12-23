using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProjectTracker.Api.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddAreasAndAccessGrants : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "AreaId",
                table: "Issues",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ProjectTrackerAccessGrants",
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
                    table.PrimaryKey("PK_ProjectTrackerAccessGrants", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProjectTrackerAccessRecomputes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ItemType = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    RootItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    RequestedBy = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    AppliedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectTrackerAccessRecomputes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProjectTrackerAreas",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    ProjectId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentId = table.Column<Guid>(type: "uuid", nullable: true),
                    Name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    Order = table.Column<int>(type: "integer", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProjectTrackerAreas", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ProjectTrackerAreas_ProjectTrackerAreas_ParentId",
                        column: x => x.ParentId,
                        principalTable: "ProjectTrackerAreas",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_ProjectTrackerAreas_Projects_ProjectId",
                        column: x => x.ProjectId,
                        principalTable: "Projects",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ProjectTrackerEffectiveGrants",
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
                    table.PrimaryKey("PK_ProjectTrackerEffectiveGrants", x => new { x.ItemId, x.PairKey, x.PolicyId });
                });

            migrationBuilder.CreateIndex(
                name: "IX_Issues_AreaId",
                table: "Issues",
                column: "AreaId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerAccessGrants_ItemType_ItemId_RoleId_PolicyId",
                table: "ProjectTrackerAccessGrants",
                columns: new[] { "ItemType", "ItemId", "RoleId", "PolicyId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerAccessGrants_PolicyId",
                table: "ProjectTrackerAccessGrants",
                column: "PolicyId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerAccessGrants_RoleId",
                table: "ProjectTrackerAccessGrants",
                column: "RoleId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerAccessGrants_TenantId_ScopeId",
                table: "ProjectTrackerAccessGrants",
                columns: new[] { "TenantId", "ScopeId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerAccessRecomputes_ScopeId_Status",
                table: "ProjectTrackerAccessRecomputes",
                columns: new[] { "ScopeId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerAreas_ParentId",
                table: "ProjectTrackerAreas",
                column: "ParentId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerAreas_ProjectId_ParentId_Name",
                table: "ProjectTrackerAreas",
                columns: new[] { "ProjectId", "ParentId", "Name" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerEffectiveGrants_PairKey_PolicyId_ItemId",
                table: "ProjectTrackerEffectiveGrants",
                columns: new[] { "PairKey", "PolicyId", "ItemId" });

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerEffectiveGrants_ScopeId",
                table: "ProjectTrackerEffectiveGrants",
                column: "ScopeId");

            migrationBuilder.CreateIndex(
                name: "IX_ProjectTrackerEffectiveGrants_SourceItemId",
                table: "ProjectTrackerEffectiveGrants",
                column: "SourceItemId");

            migrationBuilder.AddForeignKey(
                name: "FK_Issues_ProjectTrackerAreas_AreaId",
                table: "Issues",
                column: "AreaId",
                principalTable: "ProjectTrackerAreas",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Issues_ProjectTrackerAreas_AreaId",
                table: "Issues");

            migrationBuilder.DropTable(
                name: "ProjectTrackerAccessGrants");

            migrationBuilder.DropTable(
                name: "ProjectTrackerAccessRecomputes");

            migrationBuilder.DropTable(
                name: "ProjectTrackerAreas");

            migrationBuilder.DropTable(
                name: "ProjectTrackerEffectiveGrants");

            migrationBuilder.DropIndex(
                name: "IX_Issues_AreaId",
                table: "Issues");

            migrationBuilder.DropColumn(
                name: "AreaId",
                table: "Issues");
        }
    }
}
