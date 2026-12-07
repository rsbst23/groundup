using FluentAssertions;
using GroundUp.Auth.Services;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-105 design §5.1: the counted scopes of a chain. System → Tenant (inherits, nests) → Workspace
/// (does not inherit) → Item (inherits).
/// </summary>
public sealed class CountedScopesTests
{
    private static readonly ScopeLevelDto System = Level(ScopeLevelKeys.System, inherits: false, parent: null);
    private static readonly ScopeLevelDto Tenant = Level(ScopeLevelKeys.Tenant, inherits: true, parent: System.Id);
    private static readonly ScopeLevelDto Workspace = Level("workspace", inherits: false, parent: Tenant.Id);
    private static readonly ScopeLevelDto Item = Level("item", inherits: true, parent: Workspace.Id);
    private static readonly Dictionary<Guid, ScopeLevelDto> Levels = new[] { System, Tenant, Workspace, Item }.ToDictionary(l => l.Id);

    private static readonly ScopeRef SystemScope = new(System.Id, ScopeIds.System);
    private static readonly ScopeRef Acme = new(Tenant.Id, Guid.NewGuid());
    private static readonly ScopeRef AcmeWest = new(Tenant.Id, Guid.NewGuid());
    private static readonly ScopeRef Case1042 = new(Workspace.Id, Guid.NewGuid());
    private static readonly ScopeRef Exhibit = new(Item.Id, Guid.NewGuid());

    [Fact]
    public void System_IsJustSystem()
        => CountedScopes.Of(Chain(SystemScope), Levels).Should().Equal(SystemScope);

    [Fact]
    public void NestedTenants_CountEveryParentAndSystem()
        => CountedScopes.Of(Chain(AcmeWest, Acme, SystemScope), Levels).Should().Equal(AcmeWest, Acme, SystemScope);

    [Fact]
    public void Workspace_StopsAtItself()
        => CountedScopes.Of(Chain(Case1042, AcmeWest, Acme, SystemScope), Levels).Should().Equal(Case1042);

    [Fact]
    public void InheritingLevelBelowAWorkspace_StopsAtTheWorkspace()
        => CountedScopes.Of(Chain(Exhibit, Case1042, AcmeWest, Acme, SystemScope), Levels).Should().Equal(Exhibit, Case1042);

    [Fact]
    public void UnknownLevel_CountsAsNotInheriting()
    {
        var unknown = new ScopeRef(Guid.NewGuid(), Guid.NewGuid());

        CountedScopes.Of(Chain(unknown, Acme, SystemScope), Levels).Should().Equal(unknown);
    }

    private static ScopeChain Chain(params ScopeRef[] scopes)
        => new(scopes.Select((s, i) => new ScopeNode(s, "level", "Scope " + i, i + 1 < scopes.Length ? scopes[i + 1] : null)).ToList());

    private static ScopeLevelDto Level(string key, bool inherits, Guid? parent)
        => new(Guid.NewGuid(), key, key, null, parent, inherits, key == ScopeLevelKeys.Tenant, 0);
}
