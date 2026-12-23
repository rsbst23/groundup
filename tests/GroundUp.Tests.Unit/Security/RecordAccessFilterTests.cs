using FluentAssertions;
using GroundUp.Core.Entities;
using GroundUp.Core.Security;
using GroundUp.Security.Core.Configuration;
using GroundUp.Security.Core.Entities;
using GroundUp.Security.Repositories;

namespace GroundUp.Tests.Unit.Security;

/// <summary>
/// <see cref="RecordAccessFilter"/>'s rules (GU-40, Requirement 4 and 9), evaluated in memory: Off, Implied, Explicit,
/// the feature, Deny wins, records without a key, the hidden option, Two-step lists, system access.
/// </summary>
public sealed class RecordAccessFilterTests
{
    private static readonly Guid Scope = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private static readonly Guid Pair = Guid.NewGuid();
    private static readonly Guid Allow = Guid.NewGuid();
    private static readonly Guid Deny = Guid.NewGuid();
    private static readonly Guid Granted = Guid.NewGuid();
    private static readonly Guid Denied = Guid.NewGuid();
    private static readonly Guid Ungranted = Guid.NewGuid();

    private static readonly List<Record> Records =
    [
        new("Granted", Scope, Granted),
        new("Granted and denied", Scope, Denied),
        new("Ungranted", Scope, Ungranted),
        new("No key", Scope, null),
        new("Other scope", Other, Granted),
    ];

    private static readonly List<EffectiveGrant> Grants =
    [
        new() { ItemId = Granted, PairKey = Pair, PolicyId = Allow },
        new() { ItemId = Denied, PairKey = Pair, PolicyId = Allow },
        new() { ItemId = Denied, PairKey = Pair, PolicyId = Deny },
        // Someone else's grant on the ungranted item
        new() { ItemId = Ungranted, PairKey = Guid.NewGuid(), PolicyId = Allow },
    ];

    private static List<string> Visible(RecordAccessPlan plan, bool hide = false)
    {
        var filter = RecordAccessFilter.For(Type(hide), plan, Grants.AsQueryable()).Compile();
        return Records.Where(filter).Select(r => r.Title).ToList();
    }

    private static RecordAccessPlan Plan(AccessMode mode, bool feature = true, bool twoStep = false) => new()
    {
        Scopes = [new ScopeDecision(Scope, mode, feature)],
        PairKeys = [Pair],
        AllowingPolicies = [Allow],
        DenyingPolicies = [Deny],
        VisibleItems = twoStep ? [Granted] : null,
        DeniedItems = twoStep ? [Denied] : null,
    };

    [Fact]
    public void Explicit_ShowsTheGrantedAndThoseWithoutAKey_NotTheDenied_NorTheUngranted_NorAnotherScope()
    {
        Visible(Plan(AccessMode.Explicit)).Should().BeEquivalentTo(["Granted", "No key"]);
    }

    [Fact]
    public void Explicit_TwoStep_GivesTheSameRecords()
    {
        Visible(Plan(AccessMode.Explicit, twoStep: true)).Should().BeEquivalentTo(["Granted", "No key"]);
    }

    [Fact]
    public void Explicit_WithRecordsWithoutAKeyHidden_ShowsOnlyTheGranted()
    {
        Visible(Plan(AccessMode.Explicit), hide: true).Should().Equal("Granted");
    }

    [Fact]
    public void Implied_ShowsEverythingButTheDenied()
    {
        Visible(Plan(AccessMode.Implied)).Should().BeEquivalentTo(["Granted", "Ungranted", "No key"]);
        Visible(Plan(AccessMode.Implied, twoStep: true)).Should().BeEquivalentTo(["Granted", "Ungranted", "No key"]);
    }

    [Fact]
    public void Off_ShowsTheScopesRecords_WhateverTheGrants()
    {
        Visible(Plan(AccessMode.Off)).Should().HaveCount(4);
    }

    [Fact]
    public void WithoutTheFeature_ImpliedAndExplicit_ShowNothing_NotEvenRecordsWithoutAKey()
    {
        Visible(Plan(AccessMode.Explicit, feature: false)).Should().BeEmpty();
        Visible(Plan(AccessMode.Implied, feature: false)).Should().BeEmpty();
    }

    [Fact]
    public void System_ShowsEveryRecord()
    {
        Visible(RecordAccessPlan.System).Should().HaveCount(5);
    }

    [Fact]
    public void NoScopes_ShowNothing()
    {
        Visible(new RecordAccessPlan()).Should().BeEmpty();
    }

    private static SecuredType<Record> Type(bool hide) =>
        new SecurityBuilder()
            .Container<Box>(c => c.Parent(b => b.ParentId).Scope(b => b.ScopeId, "case").Named(() => "box", () => "boxes"))
            .Secure<Record>(s => s.Scope(r => r.ScopeId, "case").AccessKey(r => r.Key).InContainer<Box>()
                .Permissions("r", "c", "u", "d").HideRecordsWithoutKey(hide))
            .Build()
            .Secured<Record>();

    public sealed class Record : BaseEntity, ITenantEntity
    {
        public Record(string title, Guid scopeId, Guid? key)
        {
            Title = title;
            ScopeId = scopeId;
            Key = key;
        }

        public string Title { get; }

        public Guid ScopeId { get; }

        public Guid? Key { get; }

        public Guid TenantId { get; set; }
    }

    public sealed class Box : BaseEntity
    {
        public Guid? ParentId { get; set; }

        public Guid ScopeId { get; set; }
    }
}
