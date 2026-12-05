using FluentAssertions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;

namespace GroundUp.Tests.Unit.Services.Scopes;

/// <summary>
/// Tests for the hierarchies GroundUp ships without the auth module: System and the stand-in Tenant.
/// </summary>
public sealed class BuiltInScopeHierarchyTests
{
    [Fact]
    public async Task System_HasExactlyOneScopeWithoutParentOrChildren()
    {
        var sut = new SystemScopeHierarchy();

        (await sut.GetAncestorsAsync(ScopeIds.System)).Should().ContainSingle()
            .Which.Should().Be(new ScopeNodeInfo(ScopeIds.System, "System", null, null));
        (await sut.GetAncestorsAsync(Guid.NewGuid())).Should().BeEmpty();
        (await sut.GetNodesAsync([ScopeIds.System, Guid.NewGuid()])).Should().ContainSingle();
        (await sut.GetChildrenAsync("system", ScopeIds.System, new FilterParams())).Items.Should().BeEmpty();
        sut.LevelKey.Should().Be(ScopeLevelKeys.System);
    }

    [Fact]
    public async Task FlatTenant_AnyIdIsATopLevelTenantNamedByItsId()
    {
        var sut = new FlatTenantHierarchy();
        var tenantId = Guid.NewGuid();

        var node = (await sut.GetAncestorsAsync(tenantId)).Should().ContainSingle().Subject;

        node.ScopeId.Should().Be(tenantId);
        node.Name.Should().Be(tenantId.ToString());
        node.ParentLevelKey.Should().Be(ScopeLevelKeys.System);
        node.ParentScopeId.Should().Be(ScopeIds.System);
        sut.LevelKey.Should().Be(ScopeLevelKeys.Tenant);
    }

    [Fact]
    public async Task FlatTenant_EmptyAndSystemIdsAreNotTenants()
    {
        var sut = new FlatTenantHierarchy();

        (await sut.GetAncestorsAsync(Guid.Empty)).Should().BeEmpty();
        (await sut.GetAncestorsAsync(ScopeIds.System)).Should().BeEmpty();
        (await sut.GetNodesAsync([Guid.Empty, ScopeIds.System])).Should().BeEmpty();
    }

    [Fact]
    public async Task FlatTenant_HasNoChildren()
    {
        var page = await new FlatTenantHierarchy().GetChildrenAsync("system", ScopeIds.System, new FilterParams { PageNumber = 2, PageSize = 5 });

        page.Items.Should().BeEmpty();
        page.TotalRecords.Should().Be(0);
        page.PageNumber.Should().Be(2);
        page.PageSize.Should().Be(5);
    }
}
