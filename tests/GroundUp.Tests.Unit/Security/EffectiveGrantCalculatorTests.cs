using FluentAssertions;
using GroundUp.Core.Security;
using GroundUp.Security.Core.Entities;
using GroundUp.Security.Repositories;

namespace GroundUp.Tests.Unit.Security;

/// <summary><see cref="EffectiveGrantCalculator"/> (GU-40, D5, D6): inheritance, the nearest source, subtrees, loops.</summary>
public sealed class EffectiveGrantCalculatorTests
{
    private static readonly Guid Scope = Guid.NewGuid();
    private static readonly Guid Role = Guid.NewGuid();
    private static readonly Guid Allow = Guid.NewGuid();
    private static readonly Guid Deny = Guid.NewGuid();
    private readonly Guid _a = Guid.NewGuid(), _a1 = Guid.NewGuid(), _a2 = Guid.NewGuid(), _b = Guid.NewGuid();

    private List<ContainerNode> Tree() => [new(_a, null), new(_a1, _a), new(_a2, _a), new(_b, null)];

    private static AccessGrant Grant(Guid item, Guid policy) =>
        new() { Id = Guid.NewGuid(), ScopeId = Scope, ItemType = "Folder", ItemId = item, RoleId = Role, PolicyId = policy };

    [Fact]
    public void ForSubtrees_AGrantOnAContainer_CountsForItAndEverythingBelow_NotItsNeighbours()
    {
        var rows = EffectiveGrantCalculator.ForSubtrees(Tree(), [Grant(_a, Allow)], [_a, _b]);

        rows.Select(r => r.ItemId).Should().BeEquivalentTo([_a, _a1, _a2]);
        rows.Should().OnlyContain(r => r.SourceItemId == _a && r.PolicyId == Allow && r.PairKey == AccessPairKey.Of(Scope, Role));
    }

    [Fact]
    public void ForSubtrees_ADenyBelow_IsARowBesideTheInheritedAllow()
    {
        var rows = EffectiveGrantCalculator.ForSubtrees(Tree(), [Grant(_a, Allow), Grant(_a1, Deny)], [_a]);

        rows.Where(r => r.ItemId == _a1).Select(r => r.PolicyId).Should().BeEquivalentTo([Allow, Deny]);
        rows.Where(r => r.ItemId == _a2).Select(r => r.PolicyId).Should().Equal(Allow);
    }

    [Fact]
    public void ForSubtrees_TheSameGrantAboveAndBelow_GivesOneRow_FromTheNearest()
    {
        var rows = EffectiveGrantCalculator.ForSubtrees(Tree(), [Grant(_a, Allow), Grant(_a1, Allow)], [_a]);

        rows.Where(r => r.ItemId == _a1).Should().ContainSingle().Which.SourceItemId.Should().Be(_a1);
    }

    [Fact]
    public void ForSubtrees_ARootBelowAnotherRoot_IsComputedOnce_AndAChildRoot_InheritsFromAbove()
    {
        var both = EffectiveGrantCalculator.ForSubtrees(Tree(), [Grant(_a, Allow)], [_a, _a1]);
        both.Should().HaveCount(3);

        var child = EffectiveGrantCalculator.ForSubtrees(Tree(), [Grant(_a, Allow)], [_a1]);
        child.Should().ContainSingle().Which.ItemId.Should().Be(_a1);
    }

    [Fact]
    public void ForSubtrees_ARootNoLongerInTheTree_GivesNoRows_ButSubtreeIdsKeepsIt()
    {
        var gone = Guid.NewGuid();

        EffectiveGrantCalculator.ForSubtrees(Tree(), [Grant(gone, Allow)], [gone]).Should().BeEmpty();
        EffectiveGrantCalculator.SubtreeIds(Tree(), [gone, _a]).Should().BeEquivalentTo([gone, _a, _a1, _a2]);
    }

    [Fact]
    public void ForSubtrees_ALoop_Throws()
    {
        List<ContainerNode> loop = [new(_a, _a1), new(_a1, _a)];

        var compute = () => EffectiveGrantCalculator.ForSubtrees(loop, [], [_a]);

        compute.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ForRecords_EachGrantIsItsRecordsOnly_AndRepeatsCollapse()
    {
        var record = Guid.NewGuid();

        var rows = EffectiveGrantCalculator.ForRecords([Grant(record, Allow), Grant(record, Allow), Grant(record, Deny)]);

        rows.Should().HaveCount(2).And.OnlyContain(r => r.ItemId == record && r.SourceItemId == record);
    }
}
