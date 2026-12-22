using FluentAssertions;
using GroundUp.Events.Outbox;

namespace GroundUp.Tests.Unit.Events.Outbox;

/// <summary><see cref="OutboxRetry"/> (GU-125): 5 seconds doubling, at most an hour, spread by ±20%.</summary>
public sealed class OutboxRetryTests
{
    [Theory]
    [InlineData(1, 5)]
    [InlineData(2, 10)]
    [InlineData(3, 20)]
    [InlineData(10, 2560)]
    [InlineData(11, 3600)]
    [InlineData(40, 3600)]
    public void Delay_WithoutSpread_DoublesFromFiveSeconds_UpToAnHour(int failedAttempts, int seconds)
    {
        // A jitter of 0.5 is the middle of the spread
        OutboxRetry.Delay(failedAttempts, 0.5).Should().Be(TimeSpan.FromSeconds(seconds));
    }

    [Fact]
    public void Delay_TheSpread_IsTwentyPercentEitherWay()
    {
        OutboxRetry.Delay(1, 0).Should().Be(TimeSpan.FromSeconds(4));
        OutboxRetry.Delay(1, 1).Should().Be(TimeSpan.FromSeconds(6));
        OutboxRetry.Delay(1, 7).Should().Be(TimeSpan.FromSeconds(6), "a jitter above 1 counts as 1");
    }
}