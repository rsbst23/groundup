using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GroundUp.Auth.Data.Postgres.Migrations
{
    /// <inheritdoc />
    public partial class ImplicitRoles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AuthScopeImplicitRoles",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    LevelId = table.Column<Guid>(type: "uuid", nullable: false),
                    ScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentLevelId = table.Column<Guid>(type: "uuid", nullable: false),
                    ParentScopeId = table.Column<Guid>(type: "uuid", nullable: false),
                    RoleId = table.Column<Guid>(type: "uuid", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    CreatedBy = table.Column<string>(type: "text", nullable: true),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    UpdatedBy = table.Column<string>(type: "text", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AuthScopeImplicitRoles", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AuthScopeImplicitRoles_AuthRoles_RoleId",
                        column: x => x.RoleId,
                        principalTable: "AuthRoles",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AuthScopeImplicitRoles_LevelId_ScopeId",
                table: "AuthScopeImplicitRoles",
                columns: new[] { "LevelId", "ScopeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AuthScopeImplicitRoles_ParentScopeId_LevelId",
                table: "AuthScopeImplicitRoles",
                columns: new[] { "ParentScopeId", "LevelId" });

            migrationBuilder.CreateIndex(
                name: "IX_AuthScopeImplicitRoles_RoleId",
                table: "AuthScopeImplicitRoles",
                column: "RoleId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AuthScopeImplicitRoles");
        }
    }
}
