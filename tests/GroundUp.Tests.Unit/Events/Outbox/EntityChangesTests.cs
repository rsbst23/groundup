using FluentAssertions;
using GroundUp.Events;

namespace GroundUp.Tests.Unit.Events.Outbox;

/// <summary><see cref="EntityChanges"/> (GU-125): the changed fields of a record, camelCase, old and new.</summary>
public sealed class EntityChangesTests
{
    private sealed record Item(Guid Id, string Name, int? Count, List<string> Tags, Detail? Detail, DateTime? UpdatedAt, string? CreatedBy);

    private sealed record Detail(string Colour);

    private static readonly Guid Id = Guid.NewGuid();

    private static Item Before() => new(Id, "Sprocket", 3, ["a"], new Detail("red"), null, "rob");

    [Fact]
    public void Between_TheSameRecord_HasNoChanges()
    {
        EntityChanges.Between(Before(), Before()).Should().BeEmpty();
    }

    [Fact]
    public void Between_AChangedField_IsCamelCase_WithItsOldAndNewValue()
    {
        var changes = EntityChanges.Between(Before(), Before() with { Name = "Gear" });

        changes.Should().ContainSingle();
        changes[0].Field.Should().Be("name");
        changes[0].OldValue!.Value.GetString().Should().Be("Sprocket");
        changes[0].NewValue!.Value.GetString().Should().Be("Gear");
    }

    [Fact]
    public void Between_AValueClearedOrSet_HasNullOnThatSide()
    {
        var cleared = EntityChanges.Between(Before(), Before() with { Count = null });
        var set = EntityChanges.Between(Before() with { Count = null }, Before());

        cleared.Single().NewValue.Should().BeNull();
        cleared.Single().OldValue!.Value.GetInt32().Should().Be(3);
        set.Single().OldValue.Should().BeNull();
    }

    [Fact]
    public void Between_ANestedObjectOrList_IsOneChange_WithTheWholeValue()
    {
        var changes = EntityChanges.Between(Before(), Before() with { Tags = ["a", "b"], Detail = new Detail("blue") });

        changes.Select(c => c.Field).Should().Equal("tags", "detail");
        changes[0].NewValue!.Value.GetArrayLength().Should().Be(2);
        changes[1].NewValue!.Value.GetProperty("colour").GetString().Should().Be("blue");
    }

    [Fact]
    public void Between_TheAuditFields_AndTheIgnoredOnes_AreLeftOut()
    {
        var changes = EntityChanges.Between(
            Before(),
            Before() with { UpdatedAt = DateTime.UtcNow, CreatedBy = "someone", Name = "Gear", Count = 9 },
            ignore: ["COUNT"]);

        changes.Select(c => c.Field).Should().Equal("name");
    }
}