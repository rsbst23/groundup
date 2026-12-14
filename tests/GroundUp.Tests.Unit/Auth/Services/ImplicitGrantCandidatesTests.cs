using FluentAssertions;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Unit.Auth.TestHelpers;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-116 design §3: which counted scopes may carry an implicit role, and which scopes qualify a user at
/// each one's parent; and that an implicit grant is evaluated like any other.
/// </summary>
public sealed class ImplicitGrantCandidatesTests
{
    private static readonly Guid Acme = Guid.NewGuid();
    private static readonly Guid West = Guid.NewGuid();
    private static readonly Guid Ops = Guid.NewGuid();

    private static readonly IReadOnlyDictionary<Guid, ScopeLevelDto> Levels = new Dictionary<Guid, ScopeLevelDto>
    {
        [PermissionServiceKit.SystemLevelId] = new(PermissionServiceKit.SystemLevelId, ScopeLevelKeys.System, "System", null, null, false, false, 0),
        [PermissionServiceKit.TenantLevelId] = new(PermissionServiceKit.TenantLevelId, ScopeLevelKeys.Tenant, "Tenant", null, PermissionServiceKit.SystemLevelId, true, true, 1),
        [PermissionServiceKit.TeamLevelId] = new(PermissionServiceKit.TeamLevelId, "team", "Team", null, PermissionServiceKit.TenantLevelId, false, false, 2)
    };

    [Fact]
    public void Of_ATopLevelOrganization_None()
    {
        ImplicitGrantCandidates.Of(ScopeStubs.ChainOf(Acme), Levels).Should().BeEmpty();
    }

    [Fact]
    public void Of_System_None()
    {
        ImplicitGrantCandidates.Of(ScopeStubs.ChainOf(ScopeIds.System), Levels).Should().BeEmpty();
    }

    [Fact]
    public void Of_AChildOrganization_ItselfWithTheParentsCountedScopes()
    {
        var candidates = ImplicitGrantCandidates.Of(ScopeStubs.ChainOf(West, new Dictionary<Guid, Guid> { [West] = Acme }), Levels);

        candidates.Should().ContainSingle();
        candidates[0].ScopeId.Should().Be(West);
        candidates[0].ParentScopeId.Should().Be(Acme);
        candidates[0].ParentCountedScopeIds.Should().Equal(Acme, ScopeIds.System);
    }

    [Fact]
    public void Of_AGrandchild_EachCountedScopeWithAParentBelowSystem()
    {
        var gc = Guid.NewGuid();
        var chain = ScopeStubs.ChainOf(gc, new Dictionary<Guid, Guid> { [gc] = West, [West] = Acme });

        var candidates = ImplicitGrantCandidates.Of(chain, Levels);

        candidates.Select(c => (c.ScopeId, c.ParentScopeId)).Should().Equal((gc, West), (West, Acme));
        candidates[0].ParentCountedScopeIds.Should().Equal(West, Acme, ScopeIds.System);
    }

    [Fact]
    public void Of_ATeam_OnlyTheTeam_ItsLevelDoesNotInherit()
    {
        var chain = new ScopeChain(
        [
            new ScopeNode(PermissionServiceKit.Team(Ops), "team", "Ops", PermissionServiceKit.Tenant(West)),
            new ScopeNode(PermissionServiceKit.Tenant(West), ScopeLevelKeys.Tenant, "West", PermissionServiceKit.Tenant(Acme)),
            new ScopeNode(PermissionServiceKit.Tenant(Acme), ScopeLevelKeys.Tenant, "Acme", PermissionServiceKit.SystemScope),
            new ScopeNode(PermissionServiceKit.SystemScope, ScopeLevelKeys.System, "System", null)
        ]);

        var candidates = ImplicitGrantCandidates.Of(chain, Levels);

        candidates.Should().ContainSingle();
        candidates[0].ScopeId.Should().Be(Ops);
        candidates[0].ParentScopeId.Should().Be(West);
        candidates[0].ParentCountedScopeIds.Should().Equal(West, Acme, ScopeIds.System);
    }

    [Fact]
    public void Evaluate_AnImplicitAllowAndAnExplicitDeny_TheDenyWins()
    {
        const string key = "items.read";
        var grants = new[]
        {
            PermissionServiceKit.Allow(Ops, key, role: "Viewer", policy: "Viewers") with { ImplicitFromScopeId = West },
            PermissionServiceKit.Deny(Ops, key, role: "No Read", policy: "Limits")
        };

        var permissions = PermissionEvaluator.Evaluate(grants);

        permissions.Holds(key).Should().BeFalse();
        permissions.Denied.Should().Contain(key);
    }

    [Fact]
    public void Evaluate_AnImplicitAllowAlone_Holds()
    {
        var grants = new[] { PermissionServiceKit.Allow(Ops, "items.read", role: "Viewer") with { ImplicitFromScopeId = West } };

        PermissionEvaluator.Evaluate(grants).Holds("items.read").Should().BeTrue();
        grants[0].Effect.Should().Be(PermissionEffect.Allow);
    }
}
