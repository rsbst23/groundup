using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProjectTracker.Api.Data.Migrations
{
    /// <summary>
    /// GU-105: settings levels become the shared <c>ScopeLevels</c> table. The table is renamed, not
    /// recreated, so existing rows keep their ids and the setting definitions and values that point at
    /// them. Existing rows get a key from their name (lower case, hyphens) and the Tenant flags;
    /// <c>ScopeLevelSeeder</c> then syncs them with the registrations at startup.
    /// </summary>
    public partial class ScopeLevels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SettingDefinitionLevels_SettingLevels_SettingLevelId",
                table: "SettingDefinitionLevels");

            migrationBuilder.DropForeignKey(
                name: "FK_SettingValues_SettingLevels_LevelId",
                table: "SettingValues");

            migrationBuilder.DropForeignKey(
                name: "FK_SettingLevels_SettingLevels_ParentId",
                table: "SettingLevels");

            // The level table itself: rename, keep the rows
            migrationBuilder.RenameTable(
                name: "SettingLevels",
                newName: "ScopeLevels");

            migrationBuilder.Sql("ALTER TABLE \"ScopeLevels\" RENAME CONSTRAINT \"PK_SettingLevels\" TO \"PK_ScopeLevels\";");

            migrationBuilder.RenameColumn(
                name: "ParentId",
                table: "ScopeLevels",
                newName: "ParentLevelId");

            migrationBuilder.RenameIndex(
                name: "IX_SettingLevels_ParentId",
                table: "ScopeLevels",
                newName: "IX_ScopeLevels_ParentLevelId");

            migrationBuilder.AddColumn<string>(
                name: "Key",
                table: "ScopeLevels",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "InheritsRoles",
                table: "ScopeLevels",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "AllowsNesting",
                table: "ScopeLevels",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            // Keys for existing rows: the name in lower case with hyphens ("System" -> "system").
            // A second row with the same key gets a suffix from its id so the unique index holds.
            migrationBuilder.Sql("""
                UPDATE "ScopeLevels" AS s
                SET "Key" = k."Key"
                FROM (
                    SELECT "Id",
                           CASE WHEN row_number() OVER (PARTITION BY base ORDER BY "CreatedAt", "Id") = 1
                                THEN base
                                ELSE left(base, 40) || '-' || left("Id"::text, 8)
                           END AS "Key"
                    FROM (
                        SELECT "Id", "CreatedAt",
                               COALESCE(NULLIF(left(trim(BOTH '-' FROM lower(regexp_replace("Name", '[^A-Za-z0-9]+', '-', 'g'))), 50), ''), 'level') AS base
                        FROM "ScopeLevels"
                    ) AS b
                ) AS k
                WHERE s."Id" = k."Id";

                UPDATE "ScopeLevels" SET "InheritsRoles" = TRUE, "AllowsNesting" = TRUE WHERE "Key" = 'tenant';
                """);

            migrationBuilder.AlterColumn<string>(
                name: "Key",
                table: "ScopeLevels",
                type: "character varying(50)",
                maxLength: 50,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(50)",
                oldMaxLength: 50,
                oldNullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_ScopeLevels_Key",
                table: "ScopeLevels",
                column: "Key",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_ScopeLevels_ScopeLevels_ParentLevelId",
                table: "ScopeLevels",
                column: "ParentLevelId",
                principalTable: "ScopeLevels",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            // Definition levels: SettingLevelId -> LevelId
            migrationBuilder.RenameColumn(
                name: "SettingLevelId",
                table: "SettingDefinitionLevels",
                newName: "LevelId");

            migrationBuilder.RenameIndex(
                name: "IX_SettingDefinitionLevels_SettingLevelId",
                table: "SettingDefinitionLevels",
                newName: "IX_SettingDefinitionLevels_LevelId");

            migrationBuilder.RenameIndex(
                name: "IX_SettingDefinitionLevels_SettingDefinitionId_SettingLevelId",
                table: "SettingDefinitionLevels",
                newName: "IX_SettingDefinitionLevels_SettingDefinitionId_LevelId");

            migrationBuilder.AddForeignKey(
                name: "FK_SettingDefinitionLevels_ScopeLevels_LevelId",
                table: "SettingDefinitionLevels",
                column: "LevelId",
                principalTable: "ScopeLevels",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_SettingValues_ScopeLevels_LevelId",
                table: "SettingValues",
                column: "LevelId",
                principalTable: "ScopeLevels",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_SettingDefinitionLevels_ScopeLevels_LevelId",
                table: "SettingDefinitionLevels");

            migrationBuilder.DropForeignKey(
                name: "FK_SettingValues_ScopeLevels_LevelId",
                table: "SettingValues");

            migrationBuilder.DropForeignKey(
                name: "FK_ScopeLevels_ScopeLevels_ParentLevelId",
                table: "ScopeLevels");

            migrationBuilder.RenameIndex(
                name: "IX_SettingDefinitionLevels_SettingDefinitionId_LevelId",
                table: "SettingDefinitionLevels",
                newName: "IX_SettingDefinitionLevels_SettingDefinitionId_SettingLevelId");

            migrationBuilder.RenameIndex(
                name: "IX_SettingDefinitionLevels_LevelId",
                table: "SettingDefinitionLevels",
                newName: "IX_SettingDefinitionLevels_SettingLevelId");

            migrationBuilder.RenameColumn(
                name: "LevelId",
                table: "SettingDefinitionLevels",
                newName: "SettingLevelId");

            migrationBuilder.DropIndex(
                name: "IX_ScopeLevels_Key",
                table: "ScopeLevels");

            migrationBuilder.DropColumn(
                name: "Key",
                table: "ScopeLevels");

            migrationBuilder.DropColumn(
                name: "InheritsRoles",
                table: "ScopeLevels");

            migrationBuilder.DropColumn(
                name: "AllowsNesting",
                table: "ScopeLevels");

            migrationBuilder.RenameIndex(
                name: "IX_ScopeLevels_ParentLevelId",
                table: "ScopeLevels",
                newName: "IX_SettingLevels_ParentId");

            migrationBuilder.RenameColumn(
                name: "ParentLevelId",
                table: "ScopeLevels",
                newName: "ParentId");

            migrationBuilder.Sql("ALTER TABLE \"ScopeLevels\" RENAME CONSTRAINT \"PK_ScopeLevels\" TO \"PK_SettingLevels\";");

            migrationBuilder.RenameTable(
                name: "ScopeLevels",
                newName: "SettingLevels");

            migrationBuilder.AddForeignKey(
                name: "FK_SettingLevels_SettingLevels_ParentId",
                table: "SettingLevels",
                column: "ParentId",
                principalTable: "SettingLevels",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_SettingDefinitionLevels_SettingLevels_SettingLevelId",
                table: "SettingDefinitionLevels",
                column: "SettingLevelId",
                principalTable: "SettingLevels",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_SettingValues_SettingLevels_LevelId",
                table: "SettingValues",
                column: "LevelId",
                principalTable: "SettingLevels",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
