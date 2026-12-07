using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Seeders;

/// <summary>
/// Tests for <see cref="LevelAdminSeeder"/>: one built-in Admin per level, owned at System (GU-105).
/// </summary>
public sealed class LevelAdminSeederTests : IDisposable
{
    private static readonly ScopeLevelDto System = new(Guid.NewGuid(), "system", "System", null, null, false, false, 0);
    private static readonly ScopeLevelDto Tenant = new(Guid.NewGuid(), "tenant", "Tenant", null, System.Id, true, true, 1);
    private static readonly ScopeLevelDto Workspace = new(Guid.NewGuid(), "workspace", "Workspace", null, Tenant.Id, false, false, 2);

    private readonly AuthDbContext _dbContext;
    private readonly IScopeLevelRegistry _levels = Substitute.For<IScopeLevelRegistry>();

    public LevelAdminSeederTests()
    {
        var options = new DbContextOptionsBuilder<AuthDbContext>()
            .UseSqlite("DataSource=:memory:")
            .Options;
        _dbContext = new AuthDbContext(options);
        _dbContext.Database.OpenConnection();
        _dbContext.Database.EnsureCreated();
        GivenLevels(System, Tenant, Workspace);
    }

    public void Dispose()
    {
        _dbContext.Database.CloseConnection();
        _dbContext.Dispose();
    }

    private LevelAdminSeeder CreateSut() => new(_dbContext, _levels, NullLogger<LevelAdminSeeder>.Instance);

    private void GivenLevels(params ScopeLevelDto[] levels)
        => _levels.GetAllAsync(Arg.Any<CancellationToken>()).Returns(levels);

    [Fact]
    public void Order_Is20_AfterTheScopeLevelSeeder()
    {
        Assert.Equal(20, CreateSut().Order);
    }

    [Fact]
    public async Task SeedAsync_CreatesOneBuiltInAdminPerLevel_OwnedAtSystem()
    {
        await CreateSut().SeedAsync();

        var roles = await _dbContext.Roles.AsNoTracking().OrderBy(r => r.Name).ToListAsync();
        Assert.Equal(3, roles.Count);
        Assert.All(roles, r =>
        {
            Assert.True(r.IsBuiltIn);
            Assert.Equal(System.Id, r.OwnerLevelId);
            Assert.Equal(ScopeIds.System, r.OwnerScopeId);
        });

        var superAdmin = roles.Single(r => r.AssignableLevelId == System.Id);
        Assert.Equal(AuthRoleNames.SystemAdmin, superAdmin.Name);
        Assert.Equal(RoleType.System, superAdmin.RoleType);
        Assert.Equal(AuthRoleNames.TenantAdmin, roles.Single(r => r.AssignableLevelId == Tenant.Id).Name);
        Assert.Equal("Workspace Admin", roles.Single(r => r.AssignableLevelId == Workspace.Id).Name);
        Assert.Empty(await _dbContext.RolePolicies.ToListAsync());
    }

    [Fact]
    public async Task SeedAsync_Twice_DoesNotDuplicate()
    {
        await CreateSut().SeedAsync();
        await CreateSut().SeedAsync();

        Assert.Equal(3, await _dbContext.Roles.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_LevelRenamed_RenamesItsAdmin()
    {
        await CreateSut().SeedAsync();
        GivenLevels(System, Tenant, Workspace with { Name = "Case" });

        await CreateSut().SeedAsync();

        var role = await _dbContext.Roles.AsNoTracking().SingleAsync(r => r.AssignableLevelId == Workspace.Id);
        Assert.Equal("Case Admin", role.Name);
    }

    [Fact]
    public async Task SeedAsync_NewLevel_AddsItsAdmin()
    {
        GivenLevels(System, Tenant);
        await CreateSut().SeedAsync();
        GivenLevels(System, Tenant, Workspace);

        await CreateSut().SeedAsync();

        Assert.Equal(3, await _dbContext.Roles.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_LevelsNotSynced_SeedsNothing()
    {
        GivenLevels();

        await CreateSut().SeedAsync();

        Assert.Equal(0, await _dbContext.Roles.CountAsync());
    }
}
