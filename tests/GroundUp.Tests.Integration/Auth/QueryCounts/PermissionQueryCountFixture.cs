using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;

using GroundUp.Tests.Integration.Scopes;
namespace GroundUp.Tests.Integration.Auth.QueryCounts;

/// <summary>
/// Its own Postgres for the GU-103 query-count tests, so the 1,000 seeded tenants do not affect
/// other collections. Seeds, once:
/// <list type="bullet">
///   <item>a chain five deep: Top → Level1 → Level2 → Level3 → Leaf;</item>
///   <item>995 siblings of Level1 under Top (a parent with many children);</item>
///   <item>a user who is TenantAdmin of Top, holds a Deny in Level2, and an Allow role in Leaf;</item>
///   <item>a user with an Allow role in the top-level tenant only (depth 1).</item>
/// </list>
/// </summary>
public sealed class PermissionQueryCountFixture : IAsyncLifetime
{
    public const int SiblingCount = 995;

    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .Build();

    public string ConnectionString { get; private set; } = null!;

    public Guid Top { get; private set; }

    public Guid Leaf { get; private set; }

    /// <summary>The chain from <see cref="Leaf"/> up, most specific first.</summary>
    public IReadOnlyList<Guid> LeafChain { get; private set; } = [];

    /// <summary>TenantAdmin of Top, Deny in Level2, Allow role in Leaf.</summary>
    public Guid DeepUser { get; private set; }

    /// <summary>An Allow role in Top only.</summary>
    public Guid ShallowUser { get; private set; }

    public async Task InitializeAsync()
    {
        await _postgres.StartAsync();
        ConnectionString = _postgres.GetConnectionString();

        await using var context = CreateContext();
        await context.Database.MigrateAsync();
        await SeedAsync(context);
    }

    public Task DisposeAsync() => _postgres.DisposeAsync().AsTask();

    /// <summary>A context that reports its commands to <paramref name="counter"/>.</summary>
    public AuthDbContext CreateContext(CountingCommandInterceptor? counter = null)
    {
        var builder = new DbContextOptionsBuilder<AuthDbContext>().UseNpgsql(ConnectionString);
        if (counter is not null)
        {
            builder.AddInterceptors(counter);
        }

        return new AuthDbContext(builder.Options);
    }

    private async Task SeedAsync(AuthDbContext context)
    {
        Tenant NewTenant(string name, Tenant? parent) => new()
        {
            Name = name,
            Slug = $"qc-{name.ToLowerInvariant()}-{Guid.NewGuid():N}",
            Parent = parent,
            TenantType = TenantType.Standard,
            OnboardingMode = OnboardingMode.InviteOnly,
            IsActive = true
        };

        var top = NewTenant("Top", null);
        var level1 = NewTenant("Level1", top);
        var level2 = NewTenant("Level2", level1);
        var level3 = NewTenant("Level3", level2);
        var leaf = NewTenant("Leaf", level3);
        context.Tenants.AddRange(top, level1, level2, level3, leaf);
        context.Tenants.AddRange(Enumerable.Range(0, SiblingCount).Select(i => NewTenant($"Sibling{i}", top)));
        await context.SaveChangesAsync();

        var keys = new[] { "qc.docs.read", "qc.docs.write", "qc.settings.manage" };
        var permissions = keys.Select(k => new Permission { Key = k, Name = k, Module = "qc" }).ToList();
        context.Permissions.AddRange(permissions);

        var deep = new User { ExternalUserId = $"qc-deep-{Guid.NewGuid():N}", Email = $"deep-{Guid.NewGuid():N}@qc.test", DisplayName = "Deep", IsActive = true };
        var shallow = new User { ExternalUserId = $"qc-shallow-{Guid.NewGuid():N}", Email = $"shallow-{Guid.NewGuid():N}@qc.test", DisplayName = "Shallow", IsActive = true };
        context.Users.AddRange(deep, shallow);
        await context.SaveChangesAsync();

        var tenantAdmin = TestLevels.BuiltInAdmins().TenantAdmin;

        void Member(User user, Tenant tenant) => context.Memberships.Add(
            TestLevels.Membership(user.Id, tenant.Id, MembershipStatus.Active, user.ExternalUserId));

        void RoleWith(User user, Tenant tenant, string roleName, PermissionEffect? effect, params string[] roleKeys)
        {
            // The built-in TenantAdmin is one role shared by every tenant (GU-105)
            var role = roleName == AuthRoleNames.TenantAdmin ? tenantAdmin : TestLevels.Role(tenant.Id, roleName);
            context.Roles.Add(role);
            var assignment = TestLevels.Assignment(user.Id, Guid.Empty, tenant.Id);
            assignment.Role = role;
            context.UserRoles.Add(assignment);
            if (effect is null)
            {
                return;
            }

            var policy = TestLevels.Policy(tenant.Id, $"{roleName} policy");
            context.Policies.Add(policy);
            context.RolePolicies.Add(new RolePolicy { Role = role, Policy = policy });
            foreach (var key in roleKeys)
            {
                context.PolicyPermissions.Add(new PolicyPermission
                {
                    Policy = policy, PermissionId = permissions.Single(p => p.Key == key).Id, Effect = effect.Value
                });
            }
        }

        Member(deep, top);
        Member(deep, level2);
        Member(deep, leaf);
        RoleWith(deep, top, AuthRoleNames.TenantAdmin, null);
        RoleWith(deep, level2, "Restricted", PermissionEffect.Deny, "qc.settings.manage");
        RoleWith(deep, leaf, "Editor", PermissionEffect.Allow, "qc.docs.read", "qc.docs.write");

        Member(shallow, top);
        RoleWith(shallow, top, "Reader", PermissionEffect.Allow, "qc.docs.read");
        await context.SaveChangesAsync();

        Top = top.Id;
        Leaf = leaf.Id;
        LeafChain = [leaf.Id, level3.Id, level2.Id, level1.Id, top.Id];
        DeepUser = deep.Id;
        ShallowUser = shallow.Id;
    }
}

/// <summary>xUnit collection for the query-count tests (their own container).</summary>
[CollectionDefinition("PermissionQueryCounts")]
public sealed class PermissionQueryCountCollection : ICollectionFixture<PermissionQueryCountFixture>
{
}
