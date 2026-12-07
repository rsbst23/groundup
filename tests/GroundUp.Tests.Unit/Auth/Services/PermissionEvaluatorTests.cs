using FluentAssertions;
using GroundUp.Auth.Services;
using static GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-103 and GU-105: <see cref="PermissionEvaluator"/>, the one rule behind checks and explanations
/// (design section 3). Acme is the parent of Acme West.
/// </summary>
public sealed class PermissionEvaluatorTests
{
    private static readonly Guid Acme = Guid.NewGuid();
    private static readonly Guid AcmeWest = Guid.NewGuid();

    [Fact]
    public void Evaluate_NoGrants_HoldsNothing()
    {
        var result = PermissionEvaluator.Evaluate([]);

        result.AllowAll.Should().BeFalse();
        result.Holds("docs.read").Should().BeFalse();
    }

    [Fact]
    public void Evaluate_Allow_Holds()
    {
        PermissionEvaluator.Evaluate([Allow(Acme, "docs.read")]).Holds("docs.read").Should().BeTrue();
    }

    [Fact]
    public void Evaluate_KeyNotGranted_ImplicitNo()
    {
        PermissionEvaluator.Evaluate([Allow(Acme, "docs.read")]).Holds("docs.write").Should().BeFalse();
    }

    [Fact]
    public void Evaluate_AllowAndDenyAcrossPolicies_DenyWins()
    {
        var result = PermissionEvaluator.Evaluate([
            Allow(Acme, "docs.write", policy: "Editors"),
            Deny(Acme, "docs.write", policy: "Limits")]);

        result.Holds("docs.write").Should().BeFalse();
        result.Allowed.Should().BeEmpty();
        result.Denied.Should().BeEquivalentTo("docs.write");
    }

    [Fact]
    public void Evaluate_DenyFromAnotherRole_DenyWins()
    {
        PermissionEvaluator.Evaluate([
            Allow(Acme, "docs.write", role: "Editor"),
            Deny(Acme, "docs.write", role: "Auditor")])
            .Holds("docs.write").Should().BeFalse();
    }

    [Fact]
    public void Evaluate_DenyOfOneKey_LeavesOtherKeys()
    {
        var result = PermissionEvaluator.Evaluate([
            Allow(Acme, "docs.read"), Allow(Acme, "docs.write"), Deny(Acme, "docs.write")]);

        result.Holds("docs.read").Should().BeTrue();
        result.Allowed.Should().BeEquivalentTo("docs.read");
    }

    [Fact]
    public void Evaluate_TenantAdmin_AllowsEveryKey()
    {
        var result = PermissionEvaluator.Evaluate([TenantAdmin(Acme)]);

        result.AllowAll.Should().BeTrue();
        result.AdminScopeIds.Should().BeEquivalentTo([Acme]);
        result.Holds("anything.at.all").Should().BeTrue();
    }

    [Fact]
    public void Evaluate_AdminIsFoundByTheBuiltInFlag_NotByName()
    {
        // GU-105: a tenant's own role that happens to be called "TenantAdmin" is an ordinary role
        PermissionEvaluator.Evaluate([Role(Acme, "TenantAdmin")]).AllowAll.Should().BeFalse();
        PermissionEvaluator.Evaluate([TenantAdmin(Acme) with { RoleName = "Workspace Admin" }]).AllowAll.Should().BeTrue();
    }

    [Fact]
    public void Evaluate_TenantAdminWithDenyInTheSameTenant_DenyDoesNotApply()
    {
        var result = PermissionEvaluator.Evaluate([TenantAdmin(Acme), Deny(Acme, "docs.write", role: "Auditor")]);

        result.Holds("docs.write").Should().BeTrue();
        result.Denied.Should().BeEmpty();
    }

    [Fact]
    public void Evaluate_ParentAdminWithDenyInTheChild_ChildDenyApplies()
    {
        var result = PermissionEvaluator.Evaluate([TenantAdmin(Acme), Deny(AcmeWest, "settings.manage.tenant", role: "Member")]);

        result.Holds("settings.manage.tenant").Should().BeFalse();
        result.Holds("docs.read").Should().BeTrue("the parent's admin rights still flow down for other keys");
    }

    [Fact]
    public void Evaluate_ChildAdminWithDenyInTheParent_ParentDenyApplies()
    {
        PermissionEvaluator.Evaluate([TenantAdmin(AcmeWest), Deny(Acme, "billing.view", role: "Member")])
            .Holds("billing.view").Should().BeFalse();
    }

    [Fact]
    public void Evaluate_ParentAllowWithNothingInTheChild_Inherits()
    {
        PermissionEvaluator.Evaluate([Allow(Acme, "docs.read")]).Holds("docs.read").Should().BeTrue();
    }

    [Fact]
    public void Evaluate_ParentDenyOverChildAllow_DenyWins()
    {
        PermissionEvaluator.Evaluate([Deny(Acme, "docs.write"), Allow(AcmeWest, "docs.write")])
            .Holds("docs.write").Should().BeFalse();
    }

    [Fact]
    public void Evaluate_RoleWithoutPolicies_GrantsNothing()
    {
        var result = PermissionEvaluator.Evaluate([Role(Acme, "Viewer")]);

        result.AllowAll.Should().BeFalse();
        result.Allowed.Should().BeEmpty();
        result.Grants.Should().HaveCount(1);
    }
}
