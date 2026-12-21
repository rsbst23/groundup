using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Membership;
using GroundUp.Core.Models;
using static GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-103 Requirement 5: the explanation rows (outcome, reason, sources) and their in-memory paging.
/// Acme is the parent of Acme West.
/// </summary>
public sealed class EffectivePermissionRowsTests
{
    private static readonly Guid Acme = Guid.NewGuid();
    private static readonly Guid AcmeWest = Guid.NewGuid();
    private static readonly Dictionary<Guid, string> Names = new() { [Acme] = "Acme", [AcmeWest] = "Acme West" };

    private static readonly PermissionDto DocsRead = new(Guid.NewGuid(), "docs.read", "Read docs", null, "docs", "docs", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Read, []);
    private static readonly PermissionDto DocsWrite = new(Guid.NewGuid(), "docs.write", "Write docs", null, "docs", "docs", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Write, []);
    private static readonly PermissionDto BillingView = new(Guid.NewGuid(), "billing.view", "View billing", null, "billing", "billing", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Read, []);
    private static readonly PermissionDto[] Catalogue = [DocsRead, DocsWrite, BillingView];

    [Fact]
    public void Build_PolicyAllowDenyAndNothing_OutcomesAndSources()
    {
        var rows = Rows(
            Allow(AcmeWest, "docs.read", role: "Editor", policy: "Editors"),
            Allow(AcmeWest, "docs.write", role: "Editor", policy: "Editors"),
            Deny(AcmeWest, "docs.write", role: "Auditor", policy: "No writes"));

        var read = rows.Single(r => r.Key == "docs.read");
        read.Effect.Should().Be(EffectiveDecision.Allowed);
        read.Reason.Should().Be(EffectiveReason.Policy);
        read.Sources.Should().ContainSingle(s => s.PolicyName == "Editors" && s.RoleName == "Editor" && s.TenantName == "Acme West" && s.Applies);

        var write = rows.Single(r => r.Key == "docs.write");
        write.Effect.Should().Be(EffectiveDecision.Denied);
        write.Reason.Should().Be(EffectiveReason.Policy);
        write.Sources.Should().ContainSingle().Which.Should().Match<PermissionSourceDto>(
            s => s.PolicyName == "No writes" && s.Effect == PermissionEffect.Deny && s.Applies);

        var billing = rows.Single(r => r.Key == "billing.view");
        billing.Effect.Should().Be(EffectiveDecision.NotGranted);
        billing.Reason.Should().Be(EffectiveReason.None);
        billing.Sources.Should().BeEmpty();
    }

    [Fact]
    public void Build_TenantAdmin_AllowedByTenantAdminAndShowsIgnoredDeny()
    {
        var rows = Rows(TenantAdmin(AcmeWest), Deny(AcmeWest, "docs.write", role: "Auditor", policy: "No writes"));

        var write = rows.Single(r => r.Key == "docs.write");
        write.Effect.Should().Be(EffectiveDecision.Allowed);
        write.Reason.Should().Be(EffectiveReason.TenantAdmin);
        write.Sources.Should().Contain(s => s.RoleName == "TenantAdmin" && s.PolicyId == null && s.Applies);
        write.Sources.Should().Contain(s => s.PolicyName == "No writes" && !s.Applies, "the Deny is shown, marked as not counting");
        rows.Single(r => r.Key == "billing.view").Reason.Should().Be(EffectiveReason.TenantAdmin);
    }

    [Fact]
    public void Build_ParentAdminWithChildDeny_DeniedBySource()
    {
        var rows = Rows(TenantAdmin(Acme), Deny(AcmeWest, "billing.view", role: "Member", policy: "No billing"));

        var billing = rows.Single(r => r.Key == "billing.view");
        billing.Effect.Should().Be(EffectiveDecision.Denied);
        billing.Sources.Should().ContainSingle(s => s.TenantName == "Acme West" && s.Applies);
        rows.Single(r => r.Key == "docs.read").Reason.Should().Be(EffectiveReason.TenantAdmin);
    }

    [Fact]
    public void Build_SystemAdmin_AllAllowedWithoutSources()
    {
        var report = new EffectivePermissionsReport(true, null, [], EffectivePermissions.None);

        var rows = EffectivePermissionRows.Build(report, Catalogue, Names);

        rows.Should().OnlyContain(r => r.Effect == EffectiveDecision.Allowed && r.Reason == EffectiveReason.SuperAdmin && r.Sources.Count == 0);
    }

    [Fact]
    public void Page_DefaultOrder_ModuleThenKey()
    {
        var page = EffectivePermissionRows.Page(Rows(), new FilterParams());

        page.Items.Select(r => r.Key).Should().Equal("billing.view", "docs.read", "docs.write");
        page.TotalRecords.Should().Be(3);
    }

    [Fact]
    public void Page_SortByEffectDescThenKey()
    {
        var rows = Rows(Allow(Acme, "docs.read"), Deny(Acme, "docs.write"));

        var page = EffectivePermissionRows.Page(rows, new FilterParams { SortBy = "effect desc" });

        page.Items.Select(r => r.Key).Should().Equal("billing.view", "docs.write", "docs.read");
    }

    [Theory]
    [InlineData("Denied")]
    [InlineData("denied")]
    [InlineData("1")]
    public void Page_FilterByEffectNameOrNumber(string value)
    {
        var rows = Rows(Allow(Acme, "docs.read"), Deny(Acme, "docs.write"));

        var page = EffectivePermissionRows.Page(rows, new FilterParams { Filters = new() { ["effect"] = value } });

        page.Items.Select(r => r.Key).Should().Equal("docs.write");
    }

    [Fact]
    public void Page_SeveralEffects_AnyOfThem()
    {
        var rows = Rows(Allow(Acme, "docs.read"), Deny(Acme, "docs.write"));
        var page = EffectivePermissionRows.Page(rows, new FilterParams { MultiValueFilters = new() { ["effect"] = ["Denied", "0"] } });
        page.Items.Select(r => r.Key).Should().Equal("docs.read", "docs.write");
    }

    [Fact]
    public void Page_SeveralEffects_NoneValid_Nothing()
        => EffectivePermissionRows.Page(Rows(), new FilterParams { MultiValueFilters = new() { ["effect"] = ["Maybe"] } })
            .Items.Should().BeEmpty();

    [Fact]
    public void Page_UnknownEffect_Nothing()
        => EffectivePermissionRows.Page(Rows(), new FilterParams { Filters = new() { ["effect"] = "Maybe" } })
            .Items.Should().BeEmpty();

    [Fact]
    public void Page_FilterByModuleAndSearchKeyOrName()
    {
        EffectivePermissionRows.Page(Rows(), new FilterParams { Filters = new() { ["module"] = "DOCS" } })
            .Items.Select(r => r.Key).Should().Equal("docs.read", "docs.write");
        EffectivePermissionRows.Page(Rows(), new FilterParams { SearchTerm = "billing" })
            .Items.Select(r => r.Key).Should().Equal("billing.view");
        EffectivePermissionRows.Page(Rows(), new FilterParams { SearchTerm = "write docs" })
            .Items.Select(r => r.Key).Should().Equal("docs.write");
    }

    [Fact]
    public void Page_PagesAndIgnoresUnknownFields()
    {
        var page = EffectivePermissionRows.Page(Rows(), new FilterParams
        {
            PageNumber = 2,
            PageSize = 2,
            SortBy = "nonsense,key desc",
            Filters = new() { ["tenantId"] = "x" }
        });

        page.Items.Select(r => r.Key).Should().Equal("billing.view");
        page.TotalRecords.Should().Be(3);
    }

    private static List<EffectivePermissionDto> Rows(params ScopedGrantDto[] grants)
    {
        var report = new EffectivePermissionsReport(false, null, [], PermissionEvaluator.Evaluate(grants));
        return EffectivePermissionRows.Build(report, Catalogue, Names);
    }
}
