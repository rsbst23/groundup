using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Data.Postgres.Migrations;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace GroundUp.Tests.Integration.Auth.Migrations;

/// <summary>
/// The <c>ScopedAccess</c> migration (GU-105 task 5): memberships, roles, policies and assignments
/// move to scopes, it refuses a database that has auth data, and the new unique keys hold. Also the
/// built-in Admin seeder on Postgres. Each test gets its own database.
/// </summary>
public sealed class ScopedAccessMigrationTests : IClassFixture<ScopedAccessMigrationTests.ContainerFixture>
{
    private const string LastBeforeScopedAccess = "20261128220800_AddPolicyPermissionEffect";
    private readonly string _connectionString;

    public ScopedAccessMigrationTests(ContainerFixture fixture)
    {
        _connectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Database = $"mig_{Guid.NewGuid():N}"
        }.ConnectionString;
    }

    /// <summary>One Postgres container shared by the tests in this class.</summary>
    public sealed class ContainerFixture : IAsyncLifetime
    {
        private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
            .WithImage("postgres:16-alpine")
            .Build();

        public string ConnectionString { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            await _postgres.StartAsync();
            ConnectionString = _postgres.GetConnectionString();
        }

        public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();
    }

    // ── The migration ─────────────────────────────────────────────

    [Fact]
    public async Task Up_EmptyDatabase_ReplacesUserTenantsWithMemberships()
    {
        await MigrateToAsync(null);

        (await TableExistsAsync("AuthMemberships")).Should().BeTrue();
        (await TableExistsAsync("AuthUserTenants")).Should().BeFalse();
        (await ColumnsAsync("AuthRoles")).Should().Contain(["OwnerLevelId", "OwnerScopeId", "AssignableLevelId", "IsBuiltIn"])
            .And.NotContain(["TenantId", "IsSystem"]);
        (await ColumnsAsync("AuthPolicies")).Should().Contain(["OwnerLevelId", "OwnerScopeId"]).And.NotContain("TenantId");
        (await ColumnsAsync("AuthUserRoles")).Should().Contain(["LevelId", "ScopeId"]).And.NotContain("TenantId");
    }

    [Theory]
    [InlineData("AuthTenants")]
    [InlineData("AuthRoles")]
    public async Task Up_AuthDataPresent_StopsAndPointsAtTheResetScript(string table)
    {
        await MigrateToAsync(LastBeforeScopedAccess);
        var tenant = Guid.NewGuid();
        await ExecuteAsync(
            "INSERT INTO \"AuthTenants\" (\"Id\", \"Name\", \"Slug\", \"TenantType\", \"OnboardingMode\", \"IsActive\", \"CreatedAt\", \"IsDeleted\") " +
            $"VALUES ('{tenant}', 'Acme', 'acme-{Guid.NewGuid():N}', 0, 0, true, now(), false)");
        if (table == "AuthRoles")
        {
            await ExecuteAsync(
                "INSERT INTO \"AuthRoles\" (\"Id\", \"Name\", \"RoleType\", \"TenantId\", \"IsSystem\", \"CreatedAt\") " +
                $"VALUES ('{Guid.NewGuid()}', 'SuperAdmin', 0, '{tenant}', true, now())");
        }

        var migrate = () => MigrateToAsync(null);

        var error = (await migrate.Should().ThrowAsync<PostgresException>()).Which;
        error.MessageText.Should().Be(ScopedAccess.NotEmptyMessage);
        (await TableExistsAsync("AuthUserTenants")).Should().BeTrue("nothing changed");
    }

    // ── Unique keys and the parent link ───────────────────────────

    [Fact]
    public async Task After_RoleNamesAreUniquePerOwnerScopeIgnoringCase()
    {
        await MigrateToAsync(null);
        var acme = Guid.NewGuid();
        var globex = Guid.NewGuid();

        await AddAsync(TestLevels.Role(acme, "Member"), TestLevels.Role(globex, "Member"));
        var duplicate = () => AddAsync(TestLevels.Role(acme, "member"));

        await duplicate.Should().ThrowAsync<DbUpdateException>();
        (await ScalarAsync<long>("SELECT count(*) FROM \"AuthRoles\"")).Should().Be(2);
    }

    [Fact]
    public async Task After_PolicyNamesAreUniquePerOwnerScopeIgnoringCase()
    {
        await MigrateToAsync(null);
        var acme = Guid.NewGuid();

        await AddAsync(TestLevels.Policy(acme, "Readers"), TestLevels.Policy(Guid.NewGuid(), "Readers"));
        var duplicate = () => AddAsync(TestLevels.Policy(acme, "READERS"));

        await duplicate.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task After_OneMembershipPerUserAndScope()
    {
        await MigrateToAsync(null);
        var user = await AddUserAsync();
        var acme = Guid.NewGuid();

        await AddAsync(TestLevels.Membership(user, acme), TestLevels.Membership(user, ScopeIds.System));
        var duplicate = () => AddAsync(TestLevels.Membership(user, acme, MembershipStatus.Pending));

        await duplicate.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task After_AnAssignmentIsUniquePerUserRoleScopeAndSource()
    {
        await MigrateToAsync(null);
        var user = await AddUserAsync();
        var acme = Guid.NewGuid();
        var role = TestLevels.Role(acme, "Editor");
        await AddAsync(role);

        await AddAsync(
            TestLevels.Assignment(user, role.Id, acme),
            TestLevels.Assignment(user, role.Id, acme, RoleAssignmentSource.Invitation),
            TestLevels.Assignment(user, role.Id, Guid.NewGuid()));
        var duplicate = () => AddAsync(TestLevels.Assignment(user, role.Id, acme));

        await duplicate.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task After_AMembershipWithChildrenCannotBeDeleted()
    {
        await MigrateToAsync(null);
        var user = await AddUserAsync();
        var parent = TestLevels.Membership(user, Guid.NewGuid());
        await AddAsync(parent);
        var child = TestLevels.Membership(user, Guid.NewGuid());
        child.ParentMembershipId = parent.Id;
        await AddAsync(child);

        var delete = () => ExecuteAsync($"DELETE FROM \"AuthMemberships\" WHERE \"Id\" = '{parent.Id}'");

        await delete.Should().ThrowAsync<PostgresException>();
    }

    // ── The built-in Admin seeder on Postgres ─────────────────────

    [Fact]
    public async Task LevelAdminSeeder_TwiceOnPostgres_OneBuiltInAdminPerLevel()
    {
        await MigrateToAsync(null);

        for (var run = 0; run < 2; run++)
        {
            await using var context = CreateContext();
            await new LevelAdminSeeder(context, TestLevels.Registry, NullLogger<LevelAdminSeeder>.Instance).SeedAsync();
        }

        await using var verify = CreateContext();
        var roles = await verify.Roles.AsNoTracking().ToListAsync();
        roles.Should().HaveCount(2).And.OnlyContain(r => r.IsBuiltIn && r.OwnerScopeId == ScopeIds.System);
        roles.Select(r => r.AssignableLevelId).Should().BeEquivalentTo([TestLevels.SystemId, TestLevels.TenantId]);
    }

    // ── Helpers ───────────────────────────────────────────────────

    private AuthDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AuthDbContext>().UseNpgsql(_connectionString).Options);

    /// <summary>Migrates to <paramref name="target"/>, or to the latest migration when null.</summary>
    private async Task MigrateToAsync(string? target)
    {
        await using var context = CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(target);
    }

    private async Task AddAsync(params object[] entities)
    {
        await using var context = CreateContext();
        context.AddRange(entities);
        await context.SaveChangesAsync();
    }

    private async Task<Guid> AddUserAsync()
    {
        var user = new User { Email = $"{Guid.NewGuid():N}@example.com", DisplayName = "Someone", IsActive = true };
        await AddAsync(user);
        return user.Id;
    }

    private async Task<bool> TableExistsAsync(string table)
        => await ScalarAsync<bool>($"SELECT EXISTS (SELECT 1 FROM information_schema.tables WHERE table_name = '{table}')");

    private async Task<List<string>> ColumnsAsync(string table)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            $"SELECT column_name FROM information_schema.columns WHERE table_name = '{table}'", connection);
        await using var reader = await command.ExecuteReaderAsync();
        var columns = new List<string>();
        while (await reader.ReadAsync())
        {
            columns.Add(reader.GetString(0));
        }

        return columns;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(_connectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync())!;
    }
}
