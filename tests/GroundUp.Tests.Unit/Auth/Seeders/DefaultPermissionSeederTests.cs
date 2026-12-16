using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Tests.Unit.Auth.Permissions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Seeders;

public sealed class DefaultPermissionSeederTests : IDisposable
{
    private readonly AuthDbContext _dbContext;
    private readonly ILogger<DefaultPermissionSeeder> _logger = Substitute.For<ILogger<DefaultPermissionSeeder>>();

    public DefaultPermissionSeederTests()
    {
        var options = new DbContextOptionsBuilder<AuthDbContext>()
            .UseSqlite("DataSource=:memory:")
            .Options;
        _dbContext = new AuthDbContext(options);
        _dbContext.Database.OpenConnection();
        _dbContext.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _dbContext.Database.CloseConnection();
        _dbContext.Dispose();
    }

    /// <summary>The framework's own definitions, as AddGroundUpAuth registers them.</summary>
    private static PermissionCatalog FrameworkCatalog()
        => new([new AuthPermissionDefinitions(), new SettingsPermissionDefinitions()]);

    private DefaultPermissionSeeder Create(PermissionCatalog? catalog = null)
        => new(_dbContext, catalog ?? FrameworkCatalog(), _logger);

    [Fact]
    public void Order_Is10()
        => Assert.Equal(10, Create().Order);

    [Fact]
    public async Task SeedAsync_EmptyDatabase_CreatesEveryDefinition()
    {
        var catalog = FrameworkCatalog();

        await Create(catalog).SeedAsync();

        var keys = await _dbContext.Permissions.Select(p => p.Key).ToListAsync();
        Assert.Equal(29, keys.Count);
        Assert.Equal(catalog.All.Select(d => d.Key).Order(), keys.Order());
    }

    [Fact]
    public async Task SeedAsync_CopiesTextAndMetadataFromTheDefinition()
    {
        await Create().SeedAsync();

        var row = await _dbContext.Permissions.SingleAsync(p => p.Key == "settings.update");
        var definition = FrameworkCatalog().Find("settings.update")!;
        Assert.Equal(definition.Name, row.Name);
        Assert.Equal(definition.Description, row.Description);
        Assert.Equal("settings", row.Module);
        Assert.Equal("settings", row.Resource);
        Assert.Equal(PermissionAccessLevel.Write, row.AccessLevel);
        Assert.Equal(["settings.read"], row.Requires);
    }

    [Fact]
    public async Task SeedAsync_ThreePartKey_StoresItsResource()
    {
        await Create().SeedAsync();

        var row = await _dbContext.Permissions.SingleAsync(p => p.Key == "auth.role-policies.create");
        Assert.Equal("auth", row.Module);
        Assert.Equal("role-policies", row.Resource);
        Assert.Equal(PermissionAccessLevel.PermissionsManagement, row.AccessLevel);
        Assert.Equal(["auth.roles.read", "auth.policies.read"], row.Requires);
    }

    [Fact]
    public async Task SeedAsync_ReadKey_HasNoRequires()
    {
        await Create().SeedAsync();

        var row = await _dbContext.Permissions.SingleAsync(p => p.Key == "auth.members.read");
        Assert.Empty(row.Requires);
    }

    [Fact]
    public async Task SeedAsync_Idempotent_RunningTwiceDoesNotDuplicate()
    {
        var sut = Create();

        await sut.SeedAsync();
        await sut.SeedAsync();

        Assert.Equal(29, await _dbContext.Permissions.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_RowWithOldText_IsUpdatedAndKeepsItsId()
    {
        var stale = new Permission
        {
            Key = "auth.members.read",
            Name = "Old name",
            Description = "Old description",
            Module = "auth",
            Resource = "",
            AccessLevel = PermissionAccessLevel.Write,
            Requires = ["auth.roles.read"]
        };
        _dbContext.Permissions.Add(stale);
        await _dbContext.SaveChangesAsync();
        var id = stale.Id;

        await Create().SeedAsync();

        var row = await _dbContext.Permissions.AsNoTracking().SingleAsync(p => p.Key == "auth.members.read");
        var definition = FrameworkCatalog().Find("auth.members.read")!;
        Assert.Equal(id, row.Id);
        Assert.Equal(definition.Name, row.Name);
        Assert.Equal(definition.Description, row.Description);
        Assert.Equal("members", row.Resource);
        Assert.Equal(PermissionAccessLevel.Read, row.AccessLevel);
        Assert.Empty(row.Requires);
        Assert.Equal(29, await _dbContext.Permissions.CountAsync());
    }

    [Fact]
    public async Task SeedAsync_KeyDefinedByAnApplicationProvider_IsSeededWithTheFrameworkKeys()
    {
        var app = PermissionDefinitions.Provider(PermissionDefinitions.Read("orders.read"));
        var catalog = new PermissionCatalog([new AuthPermissionDefinitions(), new SettingsPermissionDefinitions(), app]);

        await Create(catalog).SeedAsync();

        Assert.Equal(30, await _dbContext.Permissions.CountAsync());
        Assert.Equal("orders", (await _dbContext.Permissions.SingleAsync(p => p.Key == "orders.read")).Module);
    }

    [Fact]
    public async Task SeedAsync_RowNoDefinitionLists_IsKeptAndWarnedAboutOnce()
    {
        _dbContext.Permissions.Add(new Permission { Key = "auth.roles.write", Name = "Write Roles", Module = "auth" });
        _dbContext.Permissions.Add(new Permission { Key = "settings.manage", Name = "Manage Settings", Module = "settings" });
        await _dbContext.SaveChangesAsync();

        await Create().SeedAsync();

        // Nothing is deleted: a reset clears it in dev
        Assert.True(await _dbContext.Permissions.AnyAsync(p => p.Key == "auth.roles.write"));
        Assert.True(await _dbContext.Permissions.AnyAsync(p => p.Key == "settings.manage"));
        var warnings = _logger.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(ILogger.Log) && (LogLevel)c.GetArguments()[0]! == LogLevel.Warning)
            .ToList();
        var warning = Assert.Single(warnings);
        var message = warning.GetArguments()[2]!.ToString()!;
        Assert.Contains("auth.roles.write", message);
        Assert.Contains("settings.manage", message);
        Assert.Contains("dev-reset.ps1", message);
    }

    [Fact]
    public async Task SeedAsync_EveryRowIsDefined_LogsNoWarning()
    {
        await Create().SeedAsync();
        await Create().SeedAsync();

        Assert.DoesNotContain(_logger.ReceivedCalls(), c =>
            c.GetMethodInfo().Name == nameof(ILogger.Log) && (LogLevel)c.GetArguments()[0]! == LogLevel.Warning);
    }

    [Fact]
    public async Task SeedAsync_KeyDefinedByTwoProviders_FirstWinsAndNothingThrows()
    {
        var first = PermissionDefinitions.Read("orders.read") with { Name = "First" };
        var second = PermissionDefinitions.Read("orders.read") with { Name = "Second" };
        var catalog = new PermissionCatalog([PermissionDefinitions.Provider(first), PermissionDefinitions.Provider(second)]);

        await Create(catalog).SeedAsync();

        Assert.Equal("First", (await _dbContext.Permissions.SingleAsync()).Name);
    }
}
