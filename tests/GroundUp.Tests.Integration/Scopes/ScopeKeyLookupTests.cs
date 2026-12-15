using FluentAssertions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres.Scopes;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;
using GroundUp.Tests.Host.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace GroundUp.Tests.Integration.Scopes;

/// <summary>
/// GU-117 task 1: a scope found by its level's key under its parent (<c>FindByKeyAsync</c>), and keys
/// on every scope a hierarchy returns. An organization's key is its slug (unique everywhere), a team's
/// its key (unique in its tenant). On the hierarchy fixture's 10,000 teams.
/// </summary>
[Collection("ScopeHierarchy")]
public sealed class ScopeKeyLookupTests
{
    private readonly ScopeHierarchyFixture _fixture;

    public ScopeKeyLookupTests(ScopeHierarchyFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Tenant_FindByKey_TheSlugInAnyCase()
    {
        await using var auth = _fixture.CreateAuthContext();
        var slug = await SlugAsync(auth, _fixture.Leaf);

        var found = await new TenantScopeHierarchy(auth).FindByKeyAsync(ScopeLevelKeys.System, ScopeIds.System, slug.ToUpperInvariant());

        found.Should().NotBeNull();
        found!.ScopeId.Should().Be(_fixture.Leaf);
        found.Key.Should().Be(slug);
        found.ParentLevelKey.Should().Be(ScopeLevelKeys.Tenant, "Leaf is a child organization");
    }

    [Fact]
    public async Task Tenant_FindByKey_MissingDeletedOrInactive_Null()
    {
        await using var auth = _fixture.CreateAuthContext();
        var inactive = new Tenant
        {
            Name = "Inactive",
            Slug = $"sh-inactive-{Guid.NewGuid():N}",
            ParentTenantId = _fixture.UnderGone,
            TenantType = TenantType.Standard,
            OnboardingMode = OnboardingMode.InviteOnly,
            IsActive = false
        };
        auth.Tenants.Add(inactive);
        await auth.SaveChangesAsync();
        var hierarchy = new TenantScopeHierarchy(auth);
        var goneSlug = await auth.Tenants.IgnoreQueryFilters().Where(t => t.Id == _fixture.Gone).Select(t => t.Slug).SingleAsync();

        (await hierarchy.FindByKeyAsync(ScopeLevelKeys.System, ScopeIds.System, "sh-no-such-organization")).Should().BeNull();
        (await hierarchy.FindByKeyAsync(ScopeLevelKeys.System, ScopeIds.System, goneSlug)).Should().BeNull("Gone is soft-deleted");
        (await hierarchy.FindByKeyAsync(ScopeLevelKeys.System, ScopeIds.System, inactive.Slug)).Should().BeNull();
    }

    [Fact]
    public async Task Tenant_EveryRead_CarriesTheSlug()
    {
        await using var auth = _fixture.CreateAuthContext();
        var hierarchy = new TenantScopeHierarchy(auth);
        var slug = await SlugAsync(auth, _fixture.Leaf);

        var ancestors = await hierarchy.GetAncestorsAsync(_fixture.Leaf);
        var nodes = await hierarchy.GetNodesAsync([_fixture.Leaf]);

        ancestors.Should().HaveCount(5).And.OnlyContain(a => a.Key != null && a.Key.StartsWith("sh-"));
        ancestors[0].Key.Should().Be(slug);
        nodes.Single().Key.Should().Be(slug);
    }

    [Fact]
    public async Task Team_FindByKey_AnyCase_UnderItsTenantOnly()
    {
        await using var sample = _fixture.CreateSampleContext();
        var hierarchy = new TeamScopeHierarchy(sample);

        var found = await hierarchy.FindByKeyAsync(ScopeLevelKeys.Tenant, _fixture.Leaf, "c01042");
        var elsewhere = await hierarchy.FindByKeyAsync(ScopeLevelKeys.Tenant, _fixture.Top, "C01042");
        var missing = await hierarchy.FindByKeyAsync(ScopeLevelKeys.Tenant, _fixture.Leaf, "NOPE");

        found.Should().NotBeNull();
        found!.ScopeId.Should().Be(_fixture.Team);
        found.Key.Should().Be("C01042");
        elsewhere.Should().BeNull("the key belongs to a team of Leaf");
        missing.Should().BeNull();
    }

    [Fact]
    public async Task Team_ChildrenPage_CarriesKeys()
    {
        await using var sample = _fixture.CreateSampleContext();

        var page = await new TeamScopeHierarchy(sample).GetChildrenAsync(
            ScopeLevelKeys.Tenant, _fixture.Leaf, new GroundUp.Core.Models.FilterParams { PageSize = 3 });

        page.Items.Select(i => i.Key).Should().Equal("C00000", "C00001", "C00002");
    }

    [Fact]
    public async Task Chain_EveryNodeCarriesItsKey()
    {
        await using var sample = _fixture.CreateSampleContext();
        await using var auth = _fixture.CreateAuthContext();
        GroundUp.Core.Abstractions.IScopeHierarchy[] hierarchies = [new SystemScopeHierarchy(), new TenantScopeHierarchy(auth), new TeamScopeHierarchy(sample)];
        var chains = new ScopeChainService(_fixture.Levels, hierarchies, new MemoryCache(new MemoryCacheOptions()), NullLogger<ScopeChainService>.Instance);
        var teamLevel = await _fixture.LevelIdAsync(TeamScopeHierarchy.Key);

        var chain = await chains.GetChainAsync(new ScopeRef(teamLevel, _fixture.Team));

        chain.Should().NotBeNull();
        chain!.Nodes[0].Key.Should().Be("C01042");
        chain.Nodes[1].Key.Should().Be(await SlugAsync(auth, _fixture.Leaf));
        chain.Nodes[^1].Key.Should().BeNull("System has no key");
    }

    private static Task<string> SlugAsync(GroundUp.Auth.Data.Postgres.AuthDbContext auth, Guid tenantId)
        => auth.Tenants.Where(t => t.Id == tenantId).Select(t => t.Slug).SingleAsync();
}
