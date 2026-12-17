using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Core.Roles;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static GroundUp.Tests.Unit.Auth.Permissions.PermissionDefinitions;

namespace GroundUp.Tests.Unit.Auth.Seeders;

/// <summary>Tests for <see cref="BuiltInRoleSeeder"/>: roles an application defines in code, owned at System (GU-113).</summary>
public sealed class BuiltInRoleSeederTests : IDisposable
{
    private static readonly ScopeLevelDto System = new(Guid.NewGuid(), "system", "System", null, null, false, false, 0);
    private static readonly ScopeLevelDto Tenant = new(Guid.NewGuid(), "tenant", "Tenant", null, System.Id, true, true, 1);
    private static readonly ScopeLevelDto Project = new(Guid.NewGuid(), "project", "Project", null, Tenant.Id, false, false, 2);

    private readonly AuthDbContext _dbContext;
    private readonly IScopeLevelRegistry _levels = Substitute.For<IScopeLevelRegistry>();
    private readonly PermissionCatalog _permissions = new([new Keys()]);

    private sealed class Keys : IPermissionDefinitionProvider
    {
        public IReadOnlyList<PermissionDefinition> GetDefinitions() =>
            [Read("projects.projects.read"), Valid("projects.projects.update", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Write, "projects.projects.read")];
    }

    private sealed class Roles(params BuiltInRoleDefinition[] roles) : IBuiltInRoleProvider
    {
        public IReadOnlyList<BuiltInRoleDefinition> GetDefinitions() => roles;
    }

    public BuiltInRoleSeederTests()
    {
        var options = new DbContextOptionsBuilder<AuthDbContext>().UseSqlite("DataSource=:memory:").Options;
        _dbContext = new AuthDbContext(options);
        _dbContext.Database.OpenConnection();
        _dbContext.Database.EnsureCreated();
        _levels.GetAllAsync(Arg.Any<CancellationToken>()).Returns(new[] { System, Tenant, Project });
        foreach (var definition in _permissions.All)
        {
            _dbContext.Permissions.Add(new Permission { Key = definition.Key, Name = definition.Name, Module = definition.Module });
        }

        _dbContext.SaveChanges();
    }

    public void Dispose()
    {
        _dbContext.Database.CloseConnection();
        _dbContext.Dispose();
    }

    private BuiltInRoleSeeder Seeder(params BuiltInRoleDefinition[] roles)
        => new(_dbContext, new BuiltInRoleCatalog([new Roles(roles)]), _permissions, _levels, NullLogger<BuiltInRoleSeeder>.Instance);

    private static BuiltInRoleDefinition Viewer(params string[] keys)
        => new("Project Viewer", "Opens a project and reads it.", "project", keys.Length == 0 ? ["projects.projects.read"] : keys);

    private async Task<List<string>> PolicyKeysAsync(string name)
        => await _dbContext.PolicyPermissions.AsNoTracking()
            .Where(pp => pp.Policy.Name == name).Select(pp => pp.Permission.Key).OrderBy(k => k).ToListAsync();

    [Fact]
    public void Order_Is30_AfterThePermissionAndLevelAdminSeeders()
        => Seeder().Order.Should().Be(30);

    [Fact]
    public async Task SeedAsync_CreatesTheRoleAndItsPolicy_OwnedAtSystem()
    {
        await Seeder(Viewer()).SeedAsync();

        var role = await _dbContext.Roles.AsNoTracking().Include(r => r.RolePolicies).SingleAsync(r => r.Name == "Project Viewer");
        role.IsBuiltIn.Should().BeFalse();
        role.OwnerLevelId.Should().Be(System.Id);
        role.OwnerScopeId.Should().Be(ScopeIds.System);
        role.AssignableLevelId.Should().Be(Project.Id);
        role.RolePolicies.Should().ContainSingle();
        var policy = await _dbContext.Policies.AsNoTracking().SingleAsync(p => p.Name == "Project Viewer");
        policy.OwnerScopeId.Should().Be(ScopeIds.System);
        role.RolePolicies.Single().PolicyId.Should().Be(policy.Id);
        (await PolicyKeysAsync("Project Viewer")).Should().Equal("projects.projects.read");
    }

    [Fact]
    public async Task SeedAsync_Twice_ChangesNothing()
    {
        await Seeder(Viewer()).SeedAsync();
        await Seeder(Viewer()).SeedAsync();

        (await _dbContext.Roles.CountAsync()).Should().Be(1);
        (await _dbContext.Policies.CountAsync()).Should().Be(1);
        (await _dbContext.RolePolicies.CountAsync()).Should().Be(1);
        (await _dbContext.PolicyPermissions.CountAsync()).Should().Be(1);
    }

    [Fact]
    public async Task SeedAsync_ChangedDefinition_AddsAndRemovesPermissionsAndUpdatesTheDescription()
    {
        await Seeder(Viewer()).SeedAsync();
        var changed = new BuiltInRoleDefinition("Project Viewer", "A new description.", "project", ["projects.projects.update"]);
        await Seeder(changed).SeedAsync();

        (await PolicyKeysAsync("Project Viewer")).Should().Equal("projects.projects.update");
        (await _dbContext.Roles.AsNoTracking().SingleAsync()).Description.Should().Be("A new description.");
    }

    [Fact]
    public async Task SeedAsync_APermissionLoweredToDeny_IsSetBackToAllow()
    {
        await Seeder(Viewer()).SeedAsync();
        var row = await _dbContext.PolicyPermissions.SingleAsync();
        row.Effect = GroundUp.Auth.Core.Enums.PermissionEffect.Deny;
        await _dbContext.SaveChangesAsync();

        await Seeder(Viewer()).SeedAsync();

        (await _dbContext.PolicyPermissions.AsNoTracking().SingleAsync()).Effect.Should().Be(GroundUp.Auth.Core.Enums.PermissionEffect.Allow);
    }

    [Fact]
    public async Task SeedAsync_ARoleNoDefinitionListsAnyMore_IsKept()
    {
        await Seeder(Viewer()).SeedAsync();
        await Seeder(new BuiltInRoleDefinition("Project Member", "Edits.", "project", ["projects.projects.read"])).SeedAsync();

        (await _dbContext.Roles.Select(r => r.Name).OrderBy(n => n).ToListAsync()).Should().Equal("Project Member", "Project Viewer");
    }

    [Fact]
    public async Task SeedAsync_AnUnknownPermission_StopsTheStartNamingIt()
    {
        var act = () => Seeder(Viewer("projects.projects.delete")).SeedAsync();

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("'projects.projects.delete' is not in the permission catalogue");
        (await _dbContext.Roles.CountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task SeedAsync_AnUnknownLevel_StopsTheStartNamingIt()
    {
        var act = () => Seeder(new BuiltInRoleDefinition("Project Viewer", "Reads.", "board", ["projects.projects.read"])).SeedAsync();

        (await act.Should().ThrowAsync<InvalidOperationException>()).Which.Message.Should().Contain("level 'board' is not registered");
    }

    [Fact]
    public async Task SeedAsync_WithoutDefinitions_DoesNothing()
    {
        await Seeder().SeedAsync();

        (await _dbContext.Roles.CountAsync()).Should().Be(0);
    }
}
