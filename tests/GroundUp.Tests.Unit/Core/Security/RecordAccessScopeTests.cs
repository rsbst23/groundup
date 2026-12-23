using FluentAssertions;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;

namespace GroundUp.Tests.Unit.Core.Security;

/// <summary><see cref="RecordAccessScope"/> and <see cref="RecordAccess"/> (GU-40, gap Q2).</summary>
public sealed class RecordAccessScopeTests
{
    private readonly RecordAccessScope _scope = new();

    [Fact]
    public void Current_OutsideABlock_IsNull()
    {
        _scope.Current.Should().BeNull();
    }

    [Fact]
    public void AsSystem_UntilDisposed_IsSystemWithItsReason()
    {
        using (_scope.AsSystem("Recompute"))
        {
            _scope.Current!.IsSystem.Should().BeTrue();
            _scope.Current.Reason.Should().Be("Recompute");
            _scope.Current.UserId.Should().BeNull();
        }

        _scope.Current.Should().BeNull();
    }

    [Fact]
    public void AsUser_InsideAsSystem_RestoresTheOuterBlockWhenDisposed()
    {
        var user = Guid.NewGuid();
        using (_scope.AsSystem("Sweep"))
        {
            using (_scope.AsUser(user))
            {
                _scope.Current!.UserId.Should().Be(user);
                _scope.Current.IsSystem.Should().BeFalse();
            }

            _scope.Current!.IsSystem.Should().BeTrue();
        }
    }

    [Fact]
    public async Task ABlock_FlowsIntoAwaitedWork_AndNotIntoWorkStartedOutside()
    {
        var user = Guid.NewGuid();
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var outside = ReadAfterAsync(gate.Task);

        using (_scope.AsUser(user))
        {
            gate.SetResult();
            (await ReadAfterAsync(Task.CompletedTask))!.UserId.Should().Be(user);
            (await outside).Should().BeNull();
        }

        async Task<RecordAccessOverride?> ReadAfterAsync(Task wait)
        {
            await wait;
            await Task.Yield();
            return _scope.Current;
        }
    }

    [Fact]
    public void Dispose_Twice_RestoresOnce()
    {
        var outer = _scope.AsUser(Guid.NewGuid());
        var inner = _scope.AsSystem("Twice");
        inner.Dispose();
        inner.Dispose();
        _scope.Current!.IsSystem.Should().BeFalse();
        outer.Dispose();
        _scope.Current.Should().BeNull();
    }

    [Fact]
    public void AsSystem_WithoutAReason_AndAsUser_WithoutAUser_AreRefused()
    {
        _scope.Invoking(s => s.AsSystem(" ")).Should().Throw<ArgumentException>();
        _scope.Invoking(s => s.AsUser(Guid.Empty)).Should().Throw<ArgumentException>();
    }

    [Fact]
    public void RecordAccess_None_AndForAScopeNotAskedAbout_HoldNothing()
    {
        var a = new ScopeRef(Guid.NewGuid(), Guid.NewGuid());
        var none = RecordAccess.None([a, a]);
        none.Scopes.Should().ContainSingle().Which.Should().BeEquivalentTo(ScopeAccess.None(a));
        none.For(new ScopeRef(Guid.NewGuid(), Guid.NewGuid())).FeatureHeld.Should().BeFalse();
        none.AllowingPolicies.Should().BeEmpty();
    }
}
