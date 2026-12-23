using FluentAssertions;
using GroundUp.Core.Security;
using NSubstitute;

namespace GroundUp.Tests.Unit.Core.Security;

/// <summary>
/// <see cref="RecordVisibility"/>, <see cref="RecordVisibilityFilter"/> and <see cref="RecordVisibilityQuery"/> (GU-40,
/// gap Q1): the rows a reader sees of a table about records, by each row's tag; the filter and the one-row check agree.
/// </summary>
public sealed class RecordVisibilityTests
{
    private static readonly Guid Team = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();
    private static readonly Guid Granted = Guid.NewGuid();
    private static readonly Guid Denied = Guid.NewGuid();
    private static readonly Guid Ungranted = Guid.NewGuid();

    private sealed record Row(string Name, string? RecordType, Guid? Scope, Guid? Key);

    private static readonly List<Row> Rows =
    [
        new("untagged", "Issue", null, null),
        new("not secured", "Project", Team, Granted),
        new("granted", "Issue", Team, Granted),
        new("denied", "Issue", Team, Denied),
        new("ungranted", "Issue", Team, Ungranted),
        new("no key", "Issue", Team, null),
        new("other scope", "Issue", Other, Granted),
    ];

    private static RecordVisibility Issue(AccessMode mode, bool feature = true, bool hide = false) =>
        new("Issue", false, [new ScopeVisibility(Team, mode, feature)], [Granted], [Denied], hide);

    private static List<string> Visible(params RecordVisibility[] visibilities)
    {
        var query = new RecordVisibilityQuery(["Issue"], visibilities);
        var filter = RecordVisibilityFilter.For<Row>(query.SecuredRecordTypes, query.Visibilities, r => r.RecordType, r => r.Scope, r => r.Key).Compile();
        var byFilter = Rows.Where(filter).Select(r => r.Name).ToList();
        var byRow = Rows.Where(r => query.Allows(r.RecordType, r.Scope, r.Key)).Select(r => r.Name).ToList();
        byRow.Should().Equal(byFilter, "the query filter and the one-row check apply the same rule");
        return byFilter;
    }

    [Fact]
    public void Explicit_KeepsTheGrantedTheKeylessTheUntaggedAndOtherTypes()
    {
        Visible(Issue(AccessMode.Explicit)).Should().BeEquivalentTo(["untagged", "not secured", "granted", "no key"]);
    }

    [Fact]
    public void Explicit_WithKeylessHidden_DropsTheKeyless()
    {
        Visible(Issue(AccessMode.Explicit, hide: true)).Should().BeEquivalentTo(["untagged", "not secured", "granted"]);
    }

    [Fact]
    public void Implied_KeepsAllButTheDenied()
    {
        Visible(Issue(AccessMode.Implied)).Should().BeEquivalentTo(["untagged", "not secured", "granted", "ungranted", "no key"]);
    }

    [Fact]
    public void WithoutTheFeature_TheScopesRowsAreHidden_AndOffShowsThem()
    {
        Visible(Issue(AccessMode.Explicit, feature: false)).Should().BeEquivalentTo(["untagged", "not secured"]);
        Visible(Issue(AccessMode.Off)).Should().BeEquivalentTo(["untagged", "not secured", "granted", "denied", "ungranted", "no key"]);
    }

    [Fact]
    public void System_ShowsEverything_AndNoVisibility_HidesEveryTaggedRowOfTheSecuredType()
    {
        Visible(new RecordVisibility("Issue", true, [], [], [], false)).Should().HaveCount(7);
        Visible().Should().BeEquivalentTo(["untagged", "not secured"]);
    }

    [Fact]
    public async Task ForAsync_WithoutAVisibilityService_IsNull_AndAsksOncePerType()
    {
        (await RecordVisibilityQuery.ForAsync(null, [("Issue", Team)])).Should().BeNull();

        var service = NSubstitute.Substitute.For<IRecordVisibility>();
        service.SecuredRecordTypes.Returns(["Issue"]);
        service.ForAsync("Issue", NSubstitute.Arg.Any<IReadOnlyCollection<Guid>>(), NSubstitute.Arg.Any<CancellationToken>()).Returns(Issue(AccessMode.Explicit));
        var query = await RecordVisibilityQuery.ForAsync(service, [("Issue", Team), ("Issue", Other)]);

        query!.Visibilities.Should().ContainSingle();
        await service.Received(1).ForAsync("Issue", NSubstitute.Arg.Is<IReadOnlyCollection<Guid>>(s => s.Count == 2), NSubstitute.Arg.Any<CancellationToken>());
    }
}
