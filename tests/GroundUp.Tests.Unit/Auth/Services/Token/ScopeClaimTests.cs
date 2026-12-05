using FluentAssertions;
using GroundUp.Auth.Services.Token;

namespace GroundUp.Tests.Unit.Auth.Services.Token;

/// <summary>
/// Tests for <see cref="ScopeClaim"/>, the <c>scp</c> claim value (GU-105).
/// </summary>
public sealed class ScopeClaimTests
{
    [Fact]
    public void FormatThenTryParse_RoundTrips()
    {
        var id = Guid.NewGuid();

        var value = ScopeClaim.Format("workspace", id);

        value.Should().Be($"workspace:{id}");
        ScopeClaim.TryParse(value, out var key, out var scopeId).Should().BeTrue();
        key.Should().Be("workspace");
        scopeId.Should().Be(id);
    }

    [Fact]
    public void TryParse_KeyWithAColon_SplitsAtTheLastColon()
    {
        var id = Guid.NewGuid();

        ScopeClaim.TryParse($"app:case:{id}", out var key, out var scopeId).Should().BeTrue();

        key.Should().Be("app:case");
        scopeId.Should().Be(id);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("workspace")]
    [InlineData("workspace:")]
    [InlineData("workspace:not-a-guid")]
    [InlineData("workspace:00000000-0000-0000-0000-000000000000")]
    [InlineData(":0195a3c1-0000-7000-8000-000000000042")]
    public void TryParse_MalformedValue_IsFalse(string? value)
    {
        ScopeClaim.TryParse(value, out var key, out var scopeId).Should().BeFalse();

        key.Should().BeEmpty();
        scopeId.Should().BeEmpty();
    }
}
