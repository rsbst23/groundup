using FluentAssertions;
using GroundUp.Core.Security;

namespace GroundUp.Tests.Unit.Core.Security;

/// <summary><see cref="NameBasedGuid"/> and <see cref="AccessPairKey"/> (GU-40, design E2).</summary>
public sealed class NameBasedGuidTests
{
    private static readonly Guid DnsNamespace = new("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

    [Fact]
    public void Create_TheRfcExample_GivesItsUuid()
    {
        // RFC 9562, appendix A.4
        NameBasedGuid.Create(DnsNamespace, "www.example.com").Should().Be(new Guid("2ed6657d-e927-568b-95e1-2665a8aea6a2"));
    }

    [Fact]
    public void Create_IsVersion5WithTheRfcVariant()
    {
        var text = NameBasedGuid.Create(DnsNamespace, "anything").ToString();
        text[14].Should().Be('5');
        text[19].Should().BeOneOf('8', '9', 'a', 'b');
    }

    [Fact]
    public void PairKey_TheSameScopeAndRole_GiveTheSameKey()
    {
        var scope = Guid.NewGuid();
        var role = Guid.NewGuid();
        AccessPairKey.Of(scope, role).Should().Be(AccessPairKey.Of(scope, role));
    }

    [Fact]
    public void PairKey_AnotherRoleAnotherScopeOrTheTwoSwapped_GiveOtherKeys()
    {
        var scope = Guid.NewGuid();
        var role = Guid.NewGuid();
        var key = AccessPairKey.Of(scope, role);
        AccessPairKey.Of(scope, Guid.NewGuid()).Should().NotBe(key);
        AccessPairKey.Of(Guid.NewGuid(), role).Should().NotBe(key);
        AccessPairKey.Of(role, scope).Should().NotBe(key);
    }
}
