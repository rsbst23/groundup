using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Repositories;
using GroundUp.Auth.Repositories.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Testcontainers.PostgreSql;

namespace GroundUp.Tests.Integration.Auth.Repositories;

/// <summary>
/// The tenant bridge in <see cref="RoleRepository"/> (GU-105 task 5, design §4.5): the built-in
/// TenantAdmin, owned at System, is a role of every tenant, and only the Tenant level's Admin is.
/// Its own database, because a shared built-in role shows up in every tenant's role list.
/// </summary>
public sealed class RoleRepositoryBridgeTests : IClassFixture<RoleRepositoryBridgeTests.Database>
{
    private static readonly ScopeLevelDto Workspace = new(Guid.NewGuid(), "workspace", "Workspace", null, TestLevels.TenantId, false, false, 2);

    private readonly Database _db;

    public RoleRepositoryBridgeTests(Database db)
    {
        _db = db;
    }

    /// <summary>Migrated Postgres with the SuperAdmin, TenantAdmin and a Workspace Admin.</summary>
    public sealed class Database : IAsyncLifetime
    {
        private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();

        public Guid TenantAdminId { get; private set; }

        public Guid WorkspaceAdminId { get; private set; }

        public AuthScopeLevels Levels { get; } = new(Registry());

        public async Task InitializeAsync()
        {
            await _postgres.StartAsync();
            await using var context = CreateContext();
            await context.Database.MigrateAsync();

            var (superAdmin, tenantAdmin) = TestLevels.BuiltInAdmins();
            var workspaceAdmin = new Role
            {
                Name = "Workspace Admin",
                RoleType = RoleType.Application,
                OwnerLevelId = TestLevels.SystemId,
                OwnerScopeId = ScopeIds.System,
                AssignableLevelId = Workspace.Id,
                IsBuiltIn = true
            };
            context.Roles.AddRange(superAdmin, tenantAdmin, workspaceAdmin);
            await context.SaveChangesAsync();
            TenantAdminId = tenantAdmin.Id;
            WorkspaceAdminId = workspaceAdmin.Id;
        }

        public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

        public AuthDbContext CreateContext()
            => new(new DbContextOptionsBuilder<AuthDbContext>().UseNpgsql(_postgres.GetConnectionString()).Options);

        private static IScopeLevelRegistry Registry()
        {
            var levels = Substitute.For<IScopeLevelRegistry>();
            levels.GetAsync(ScopeLevelKeys.System, Arg.Any<CancellationToken>()).Returns(TestLevels.System);
            levels.GetAsync(ScopeLevelKeys.Tenant, Arg.Any<CancellationToken>()).Returns(TestLevels.Tenant);
            return levels;
        }
    }

    private RoleRepository Repository(AuthDbContext context, Guid tenantId)
        => new(context, new TenantContextOf(tenantId), _db.Levels);

    [Fact]
    public async Task GetAllAsync_EveryTenantListsTheBuiltInTenantAdminAsItsOwn_AndNotOtherLevelsAdmins()
    {
        await using var context = _db.CreateContext();
        var acme = Guid.NewGuid();
        var globex = Guid.NewGuid();
        await Repository(context, acme).AddAsync(new RoleDto(Guid.Empty, "Editor", null, RoleType.Application, acme, false));

        var acmeRoles = (await Repository(context, acme).GetAllAsync(new FilterParams { PageSize = 50 })).Data!.Items;
        var globexRoles = (await Repository(context, globex).GetAllAsync(new FilterParams { PageSize = 50 })).Data!.Items;

        acmeRoles.Select(r => r.Name).Should().BeEquivalentTo([AuthRoleNames.TenantAdmin, "Editor"]);
        acmeRoles.Should().OnlyContain(r => r.TenantId == acme);
        globexRoles.Should().ContainSingle().Which.Should().Be(
            new RoleDto(_db.TenantAdminId, AuthRoleNames.TenantAdmin, globexRoles[0].Description, RoleType.Application, globex, true));
    }

    [Fact]
    public async Task UpdateAndDelete_TheSharedTenantAdmin_NotFoundForATenant()
    {
        await using var context = _db.CreateContext();
        var repository = Repository(context, Guid.NewGuid());
        var admin = (await repository.GetByIdAsync(_db.TenantAdminId)).Data!;

        (await repository.UpdateAsync(admin.Id, admin with { Description = "Mine now" })).StatusCode.Should().Be(404);
        (await repository.DeleteAsync(admin.Id)).StatusCode.Should().Be(404);

        await using var verify = _db.CreateContext();
        (await verify.Roles.AsNoTracking().SingleAsync(r => r.Id == _db.TenantAdminId)).Description.Should().NotBe("Mine now");
    }

    [Fact]
    public async Task FindByIdAnyTenantAsync_WithATenant_OnlyTheTenantAdminReportsIt()
    {
        await using var context = _db.CreateContext();
        var repository = Repository(context, Guid.Empty);
        var tenant = Guid.NewGuid();

        (await repository.FindByIdAnyTenantAsync(_db.TenantAdminId, tenant)).Data!.TenantId.Should().Be(tenant);
        (await repository.FindByIdAnyTenantAsync(_db.WorkspaceAdminId, tenant)).Data!.TenantId.Should().Be(ScopeIds.System);
    }

    [Fact]
    public async Task GetByNameAsync_TheBuiltInNameIsTakenInEveryTenant()
    {
        await using var context = _db.CreateContext();
        var tenant = Guid.NewGuid();

        var found = await Repository(context, Guid.Empty).GetByNameAsync(tenant, "tenant admin");

        found.Data.Should().NotBeNull();
        found.Data!.Id.Should().Be(_db.TenantAdminId);
        found.Data.TenantId.Should().Be(tenant);
    }

    [Fact]
    public async Task AddAsync_StampsTheTenantAsOwnerAndTheTenantLevel()
    {
        await using var context = _db.CreateContext();
        var tenant = Guid.NewGuid();

        var created = await Repository(context, tenant).AddAsync(new RoleDto(Guid.Empty, "Viewer", null, RoleType.Workspace, Guid.NewGuid(), true));

        var row = await context.Roles.AsNoTracking().SingleAsync(r => r.Id == created.Data!.Id);
        row.OwnerScopeId.Should().Be(tenant);
        row.OwnerLevelId.Should().Be(TestLevels.TenantId);
        row.AssignableLevelId.Should().Be(TestLevels.TenantId);
        row.RoleType.Should().Be(RoleType.Workspace);
        row.IsBuiltIn.Should().BeFalse("a tenant never creates a built-in role");
    }

    private sealed class TenantContextOf(Guid tenantId) : ITenantContext
    {
        public Guid TenantId { get; set; } = tenantId;
    }
}
