using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary><see cref="EffectivePermissions.Decide"/> (GU-91): a Deny apart from nothing granted.</summary>
public sealed class EffectivePermissionsDecideTests
{
    private static EffectivePermissions With(bool allowAll, string[] allowed, string[] denied)
        => new(
            allowAll,
            new HashSet<string>(allowed, StringComparer.Ordinal),
            new HashSet<string>(denied, StringComparer.Ordinal),
            new HashSet<Guid>(),
            []);

    [Fact]
    public void Decide_AllowedByPolicy_Allowed()
        => Assert.Equal(EffectiveDecision.Allowed, With(false, ["a"], []).Decide("a"));

    [Fact]
    public void Decide_AdminRole_Allowed()
        => Assert.Equal(EffectiveDecision.Allowed, With(true, [], []).Decide("a"));

    [Fact]
    public void Decide_DeniedEvenForAnAdmin_Denied()
        => Assert.Equal(EffectiveDecision.Denied, With(true, ["a"], ["a"]).Decide("a"));

    [Fact]
    public void Decide_NothingGranted_NotGranted()
        => Assert.Equal(EffectiveDecision.NotGranted, With(false, ["b"], []).Decide("a"));

    [Fact]
    public void Holds_MatchesAllowed()
    {
        var permissions = With(false, ["a"], ["b"]);

        Assert.True(permissions.Holds("a"));
        Assert.False(permissions.Holds("b"));
        Assert.False(permissions.Holds("c"));
    }
}
