using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;

namespace GroundUp.Tests.Integration.Auth.Schema;

/// <summary>
/// The auth schema on Postgres, as the <c>Initial</c> migration creates it (GU-115): the unique keys,
/// the hand-written expression indexes, the delete rules between roles, policies, tenants and
/// memberships, and the built-in Admin seeder. Each test gets its own database.
/// </summary>
public sealed class AuthSchemaTests : IClassFixture<AuthSchemaTests.ContainerFixture>
{
    private readonly string _connectionString;

    public AuthSchemaTests(ContainerFixture fixture)
    {
        _connectionString = new NpgsqlConnectionStringBuilder(fixture.ConnectionString)
        {
            Database = $"schema_{Guid.NewGuid():N}"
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

    // ── The hand-written indexes ──────────────────────────────────

    [Theory]
    [InlineData("IX_AuthUsers_RealmName_Email_Lower")]
    [InlineData("IX_AuthRoles_Owner_LowerName")]
    [InlineData("IX_AuthPolicies_Owner_LowerName")]
    public async Task Migrate_CreatesTheExpressionIndex(string index)
    {
        await MigrateAsync();

        (await ScalarAsync<bool>($"SELECT EXISTS (SELECT 1 FROM pg_indexes WHERE indexname = '{index}')")).Should().BeTrue();
    }

    // ── Unique keys ───────────────────────────────────────────────

    [Fact]
    public async Task RoleNames_AreUniquePerOwnerScopeIgnoringCase()
    {
        await MigrateAsync();
        var acme = Guid.NewGuid();
        var globex = Guid.NewGuid();

        await AddAsync(TestLevels.Role(acme, "Member"), TestLevels.Role(globex, "Member"));
        var duplicate = () => AddAsync(TestLevels.Role(acme, "member"));

        await duplicate.Should().ThrowAsync<DbUpdateException>();
        (await ScalarAsync<long>("SELECT count(*) FROM \"AuthRoles\"")).Should().Be(2);
    }

    [Fact]
    public async Task PolicyNames_AreUniquePerOwnerScopeIgnoringCase()
    {
        await MigrateAsync();
        var acme = Guid.NewGuid();

        await AddAsync(TestLevels.Policy(acme, "Readers"), TestLevels.Policy(Guid.NewGuid(), "Readers"));
        var duplicate = () => AddAsync(TestLevels.Policy(acme, "READERS"));

        await duplicate.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Memberships_OnePerUserAndScope()
    {
        await MigrateAsync();
        var user = await AddUserAsync();
        var acme = Guid.NewGuid();

        await AddAsync(TestLevels.Membership(user, acme), TestLevels.Membership(user, ScopeIds.System));
        var duplicate = () => AddAsync(TestLevels.Membership(user, acme, MembershipStatus.Pending));

        await duplicate.Should().ThrowAsync<DbUpdateException>();
    }

    [Fact]
    public async Task Assignments_AreUniquePerUserRoleScopeAndSource()
    {
        await MigrateAsync();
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

    // ── Delete rules ──────────────────────────────────────────────

    [Fact]
    public async Task DeleteMembership_WithChildren_IsRefused()
    {
        await MigrateAsync();
        var user = await AddUserAsync();
        var parent = TestLevels.Membership(user, Guid.NewGuid());
        await AddAsync(parent);
        var child = TestLevels.Membership(user, Guid.NewGuid());
        child.ParentMembershipId = parent.Id;
        await AddAsync(child);

        var delete = () => ExecuteAsync($"DELETE FROM \"AuthMemberships\" WHERE \"Id\" = '{parent.Id}'");

        await ShouldBreakAForeignKeyAsync(delete);
    }

    [Fact]
    public async Task DeleteRole_HeldByAUser_IsRefused()
    {
        await MigrateAsync();
        var user = await AddUserAsync();
        var acme = Guid.NewGuid();
        var role = TestLevels.Role(acme, "Member");
        await AddAsync(role);
        await AddAsync(TestLevels.Assignment(user, role.Id, acme));

        var delete = () => ExecuteAsync($"DELETE FROM \"AuthRoles\" WHERE \"Id\" = '{role.Id}'");

        await ShouldBreakAForeignKeyAsync(delete);
    }

    [Fact]
    public async Task DeleteRole_ATenantsDefault_IsRefused()
    {
        await MigrateAsync();
        var tenant = new Tenant { Name = "Acme", Slug = $"acme-{Guid.NewGuid():N}" };
        await AddAsync(tenant);
        var role = TestLevels.Role(tenant.Id, "Member");
        await AddAsync(role);
        await ExecuteAsync($"UPDATE \"AuthTenants\" SET \"DefaultRoleId\" = '{role.Id}' WHERE \"Id\" = '{tenant.Id}'");

        var delete = () => ExecuteAsync($"DELETE FROM \"AuthRoles\" WHERE \"Id\" = '{role.Id}'");

        await ShouldBreakAForeignKeyAsync(delete);
    }

    [Fact]
    public async Task DeleteRole_RemovesItsPolicyLinks()
    {
        await MigrateAsync();
        var acme = Guid.NewGuid();
        var role = TestLevels.Role(acme, "Editor");
        var policy = TestLevels.Policy(acme, "Editors");
        await AddAsync(role, policy);
        await AddAsync(new RolePolicy { RoleId = role.Id, PolicyId = policy.Id });

        await ExecuteAsync($"DELETE FROM \"AuthRoles\" WHERE \"Id\" = '{role.Id}'");

        (await ScalarAsync<long>($"SELECT count(*) FROM \"AuthRolePolicies\" WHERE \"PolicyId\" = '{policy.Id}'")).Should().Be(0);
    }

    [Fact]
    public async Task DeletePolicy_UsedByARole_IsRefused_ButAnUnusedOneTakesItsPermissionLinks()
    {
        await MigrateAsync();
        var acme = Guid.NewGuid();
        var role = TestLevels.Role(acme, "Editor");
        var used = TestLevels.Policy(acme, "Used");
        var unused = TestLevels.Policy(acme, "Unused");
        var permission = new Permission { Key = $"test.things.{Guid.NewGuid():N}", Name = "Read things", Module = "test" };
        await AddAsync(role, used, unused, permission);
        await AddAsync(
            new RolePolicy { RoleId = role.Id, PolicyId = used.Id },
            new PolicyPermission { PolicyId = unused.Id, PermissionId = permission.Id });

        var deleteUsed = () => ExecuteAsync($"DELETE FROM \"AuthPolicies\" WHERE \"Id\" = '{used.Id}'");
        await ShouldBreakAForeignKeyAsync(deleteUsed);

        await ExecuteAsync($"DELETE FROM \"AuthPolicies\" WHERE \"Id\" = '{unused.Id}'");
        (await ScalarAsync<long>($"SELECT count(*) FROM \"AuthPolicyPermissions\" WHERE \"PolicyId\" = '{unused.Id}'")).Should().Be(0);
    }

    // ── The built-in Admin seeder on Postgres ─────────────────────

    [Fact]
    public async Task LevelAdminSeeder_TwiceOnPostgres_OneBuiltInAdminPerLevel()
    {
        await MigrateAsync();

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

    private async Task MigrateAsync()
    {
        await using var context = CreateContext();
        await context.Database.MigrateAsync();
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

    private static async Task ShouldBreakAForeignKeyAsync(Func<Task> act)
        => await act.Should().ThrowAsync<PostgresException>().Where(e => e.SqlState == PostgresErrorCodes.ForeignKeyViolation);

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
