using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Auth.Data.Postgres.Migrations
{
    /// <summary>
    /// GU-105: memberships, roles, policies and assignments move from tenants to scopes. Memberships
    /// are recreated as <c>AuthMemberships</c>; the rest gain level and scope columns. The data is not
    /// carried over (GU-105 D11): the migration refuses to run while these tables have rows.
    /// </summary>
    public partial class ScopedAccess : Migration
    {
        /// <summary>The guard's message, also checked by the migration tests.</summary>
        public const string NotEmptyMessage =
            "GU-105 ScopedAccess: the auth tables have data, which this migration does not carry over. Run scripts/dev-reset.ps1 first (it deletes the dev databases and the Keycloak data).";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Empty-table guard (design §4.4): nothing real is migrated by accident
            migrationBuilder.Sql($@"
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM ""AuthTenants"")
        OR EXISTS (SELECT 1 FROM ""AuthUserTenants"")
        OR EXISTS (SELECT 1 FROM ""AuthRoles"")
        OR EXISTS (SELECT 1 FROM ""AuthPolicies"")
        OR EXISTS (SELECT 1 FROM ""AuthUserRoles"") THEN
        RAISE EXCEPTION '{NotEmptyMessage}';
    END IF;
END $$;");

            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ""IX_AuthRoles_TenantId_LowerName"";");
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ""IX_AuthPolicies_TenantId_LowerName"";");

            migrationBuilder.DropForeignKey(
                name: "FK_AuthPolicies_AuthTenants_TenantId",
                table: "AuthPolicies");

            migrationBuilder.DropForeignKey(
                name: "FK_AuthRoles_AuthTenants_TenantId",
                table: "AuthRoles");

            migrationBuilder.DropForeignKey(
                name: "FK_AuthUserRoles_AuthTenants_TenantId",
                table: "AuthUserRoles");

            migrationBuilder.DropTable(
                name: "AuthUserTenants");

            migrationBuilder.DropIndex(
                name: "IX_AuthUserRoles_TenantId",
                table: "AuthUserRoles");

            migrationBuilder.DropIndex(
                name: "IX_AuthUserRoles_UserId",
                table: "AuthUserRoles");

            migrationBuilder.DropIndex(
                name: "IX_AuthUserRoles_UserId_RoleId_TenantId_Source",
                table: "AuthUserRoles");

            migrationBuilder.RenameColumn(
                name: "TenantId",
                table: "AuthUserRoles",
                newName: "ScopeId");

            migrationBuilder.RenameColumn(
                name: "TenantId",
                table: "AuthRoles",
                newName: "OwnerScopeId");

            migrationBuilder.RenameColumn(
                name: "IsSystem",
                table: "AuthRoles",
                newName: "IsBuiltIn");

            migrationBuilder.RenameIndex(
                name: "IX_AuthRoles_TenantId",
                table: "AuthRoles",
                newName: "IX_AuthRoles_OwnerScopeId");

            migrationBuilder.RenameColumn(
                name: "TenantId",
                table: "AuthPolicies",
                newName: "OwnerScopeId");

            migrationBuilder.RenameIndex(
                name: "IX_AuthPolicies_TenantId",
                table: "AuthPolicies",
                newName: "IX_AuthPolicies_OwnerScopeId");

            migrationBuilder.AddColumn<Guid>(
                name: "LevelId",
                table: "AuthUserRoles",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "AssignableLevelId",
                table: "AuthRoles",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerLevelId",
                table: "AuthRoles",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.AddColumn<Guid>(
                name: "OwnerLevelId",
                table: "AuthPolicies",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateTable(
                name: "AuthMemberships",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    LevelId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentMembershipId = table.Column<Guid>(type: "uuid", nullable: true),
                    ExternalUserId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuthMemberships", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AuthMemberships_AuthMemberships_ParentMembershipId",
                        column: x => x.ParentMembershipId,
                        principalTable: "AuthMemberships",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AuthMemberships_AuthUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AuthUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuthUserRoles_UserId_RoleId_LevelId_ScopeId_Source",
                table: "AuthUserRoles",
                columns: new[] { "UserId", "RoleId", "LevelId", "ScopeId", "Source" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuthUserRoles_UserId_ScopeId",
                table: "AuthUserRoles",
                columns: new[] { "UserId", "ScopeId" });

            migrationBuilder.CreateIndex(
                name: "IX_AuthMemberships_ParentMembershipId",
                table: "AuthMemberships",
                column: "ParentMembershipId");

            migrationBuilder.CreateIndex(
                name: "IX_AuthMemberships_ScopeId_Status",
                table: "AuthMemberships",
                columns: new[] { "ScopeId", "Status" });

            migrationBuilder.CreateIndex(
                name: "IX_AuthMemberships_UserId_LevelId_ScopeId",
                table: "AuthMemberships",
                columns: new[] { "UserId", "LevelId", "ScopeId" },
                unique: true);

            // Names are unique per owner scope ignoring case (EF cannot express lower(...) in HasIndex)
            migrationBuilder.Sql(
                @"CREATE UNIQUE INDEX ""IX_AuthRoles_Owner_LowerName"" ON ""AuthRoles"" (""OwnerLevelId"", ""OwnerScopeId"", lower(""Name""));");
            migrationBuilder.Sql(
                @"CREATE UNIQUE INDEX ""IX_AuthPolicies_Owner_LowerName"" ON ""AuthPolicies"" (""OwnerLevelId"", ""OwnerScopeId"", lower(""Name""));");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ""IX_AuthRoles_Owner_LowerName"";");
            migrationBuilder.Sql(@"DROP INDEX IF EXISTS ""IX_AuthPolicies_Owner_LowerName"";");

            migrationBuilder.DropTable(
                name: "AuthMemberships");

            migrationBuilder.DropIndex(
                name: "IX_AuthUserRoles_UserId_RoleId_LevelId_ScopeId_Source",
                table: "AuthUserRoles");

            migrationBuilder.DropIndex(
                name: "IX_AuthUserRoles_UserId_ScopeId",
                table: "AuthUserRoles");

            migrationBuilder.DropColumn(
                name: "LevelId",
                table: "AuthUserRoles");

            migrationBuilder.DropColumn(
                name: "AssignableLevelId",
                table: "AuthRoles");

            migrationBuilder.DropColumn(
                name: "OwnerLevelId",
                table: "AuthRoles");

            migrationBuilder.DropColumn(
                name: "OwnerLevelId",
                table: "AuthPolicies");

            migrationBuilder.RenameColumn(
                name: "ScopeId",
                table: "AuthUserRoles",
                newName: "TenantId");

            migrationBuilder.RenameColumn(
                name: "OwnerScopeId",
                table: "AuthRoles",
                newName: "TenantId");

            migrationBuilder.RenameColumn(
                name: "IsBuiltIn",
                table: "AuthRoles",
                newName: "IsSystem");

            migrationBuilder.RenameIndex(
                name: "IX_AuthRoles_OwnerScopeId",
                table: "AuthRoles",
                newName: "IX_AuthRoles_TenantId");

            migrationBuilder.RenameColumn(
                name: "OwnerScopeId",
                table: "AuthPolicies",
                newName: "TenantId");

            migrationBuilder.RenameIndex(
                name: "IX_AuthPolicies_OwnerScopeId",
                table: "AuthPolicies",
                newName: "IX_AuthPolicies_TenantId");

            migrationBuilder.CreateTable(
                name: "AuthUserTenants",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TenantId = table.Column<Guid>(type: "uuid", nullable: false),
                    UserId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    ExternalUserId = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Status = table.Column<int>(type: "integer", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuthUserTenants", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AuthUserTenants_AuthTenants_TenantId",
                        column: x => x.TenantId,
                        principalTable: "AuthTenants",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_AuthUserTenants_AuthUsers_UserId",
                        column: x => x.UserId,
                        principalTable: "AuthUsers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuthUserRoles_TenantId",
                table: "AuthUserRoles",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AuthUserRoles_UserId",
                table: "AuthUserRoles",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AuthUserRoles_UserId_RoleId_TenantId_Source",
                table: "AuthUserRoles",
                columns: new[] { "UserId", "RoleId", "TenantId", "Source" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuthUserTenants_TenantId",
                table: "AuthUserTenants",
                column: "TenantId");

            migrationBuilder.CreateIndex(
                name: "IX_AuthUserTenants_UserId",
                table: "AuthUserTenants",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_AuthUserTenants_UserId_TenantId",
                table: "AuthUserTenants",
                columns: new[] { "UserId", "TenantId" },
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_AuthPolicies_AuthTenants_TenantId",
                table: "AuthPolicies",
                column: "TenantId",
                principalTable: "AuthTenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AuthRoles_AuthTenants_TenantId",
                table: "AuthRoles",
                column: "TenantId",
                principalTable: "AuthTenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_AuthUserRoles_AuthTenants_TenantId",
                table: "AuthUserRoles",
                column: "TenantId",
                principalTable: "AuthTenants",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                @"CREATE UNIQUE INDEX ""IX_AuthRoles_TenantId_LowerName"" ON ""AuthRoles"" (""TenantId"", lower(""Name""));");
            migrationBuilder.Sql(
                @"CREATE UNIQUE INDEX ""IX_AuthPolicies_TenantId_LowerName"" ON ""AuthPolicies"" (""TenantId"", lower(""Name""));");
        }
    }
}
