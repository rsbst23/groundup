using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ProjectTracker.Api.Data.Migrations
{
    /// <summary>
    /// GU-105: System is an ordinary level with one scope (<c>ScopeIds.System</c>), so
    /// <c>SettingValues.ScopeId</c> becomes required and the (definition, level, scope) unique index
    /// holds for System values too. Existing rows are carried over:
    /// <list type="bullet">
    ///   <item>System values with a null scope get the System scope id. When the old index let a key
    ///   have several of them, the newest is kept.</item>
    ///   <item>Null-scope values at any other level are deleted: no scope chain can reach them.</item>
    /// </list>
    /// </summary>
    public partial class SettingValueScopeRequired : Migration
    {
        private const string SystemScopeId = "00000000-0000-0000-0000-000000000001";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                DELETE FROM "SettingValues" AS v
                USING "ScopeLevels" AS l
                WHERE v."LevelId" = l."Id" AND v."ScopeId" IS NULL AND l."Key" <> 'system';

                DELETE FROM "SettingValues"
                WHERE "Id" IN (
                    SELECT "Id" FROM (
                        SELECT v."Id",
                               row_number() OVER (
                                   PARTITION BY v."SettingDefinitionId", v."LevelId"
                                   ORDER BY COALESCE(v."UpdatedAt", v."CreatedAt") DESC, v."Id" DESC) AS rn
                        FROM "SettingValues" AS v
                        WHERE v."ScopeId" IS NULL OR v."ScopeId" = '{SystemScopeId}'
                    ) AS ranked
                    WHERE ranked.rn > 1);

                UPDATE "SettingValues" SET "ScopeId" = '{SystemScopeId}' WHERE "ScopeId" IS NULL;
                """);

            migrationBuilder.AlterColumn<Guid>(
                name: "ScopeId",
                table: "SettingValues",
                type: "uuid",
                nullable: false,
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "ScopeId",
                table: "SettingValues",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.Sql($"""
                UPDATE "SettingValues" SET "ScopeId" = NULL WHERE "ScopeId" = '{SystemScopeId}';
                """);
        }
    }
}
