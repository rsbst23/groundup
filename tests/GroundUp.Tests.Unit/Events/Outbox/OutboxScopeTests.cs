using FluentAssertions;
using GroundUp.Events.Outbox;
using NSubstitute;

namespace GroundUp.Tests.Unit.Events.Outbox;

/// <summary><see cref="OutboxScope"/> (GU-125): the transaction in progress, its after-commit work, joining.</summary>
public sealed class OutboxScopeTests
{
    private readonly IOutboxStore _store = Substitute.For<IOutboxStore>();

    [Fact]
    public async Task Complete_RunsTheWorkInOrder_AndDisposeRestoresThePreviousScope()
    {
        var done = new List<int>();
        OutboxScope.Current.Should().BeNull();
        using (var scope = OutboxScope.Begin(_store))
        {
            OutboxScope.Current.Should().BeSameAs(scope);
            scope.AfterCommit(_ => { done.Add(1); return Task.CompletedTask; });
            scope.AfterCommit(_ => { done.Add(2); return Task.CompletedTask; });
            await scope.CompleteAsync();
        }

        done.Should().Equal(1, 2);
        OutboxScope.Current.Should().BeNull();
    }

    [Fact]
    public void Dispose_WithoutComplete_DropsTheWork()
    {
        var ran = false;
        var scope = OutboxScope.Begin(_store);
        scope.AfterCommit(_ => { ran = true; return Task.CompletedTask; });

        scope.Dispose();

        ran.Should().BeFalse();
        OutboxScope.Current.Should().BeNull();
    }

    [Fact]
    public async Task Begin_OnTheSameOutbox_JoinsTheOuterScope_WhichRunsTheWork()
    {
        var ran = 0;
        using var outer = OutboxScope.Begin(_store);
        using (var inner = OutboxScope.Begin(_store))
        {
            inner.IsJoined.Should().BeTrue();
            OutboxScope.Current.Should().BeSameAs(outer);
            inner.AfterCommit(_ => { ran++; return Task.CompletedTask; });
            await inner.CompleteAsync();
            ran.Should().Be(0, "the outer transaction has not committed yet");
        }

        OutboxScope.Current.Should().BeSameAs(outer);
        await outer.CompleteAsync();
        ran.Should().Be(1);
    }

    [Fact]
    public void Begin_OnAnotherOutbox_OpensItsOwnScope_ThenTheOuterIsCurrentAgain()
    {
        var other = Substitute.For<IOutboxStore>();
        using var outer = OutboxScope.Begin(_store);
        using (var inner = OutboxScope.Begin(other))
        {
            inner.IsJoined.Should().BeFalse();
            OutboxScope.Current!.Store.Should().BeSameAs(other);
        }

        OutboxScope.Current.Should().BeSameAs(outer);
    }
}