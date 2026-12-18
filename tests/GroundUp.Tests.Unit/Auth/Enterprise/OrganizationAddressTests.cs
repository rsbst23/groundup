using FluentAssertions;
using GroundUp.Auth.Services.Enterprise;

namespace GroundUp.Tests.Unit.Auth.Enterprise;

/// <summary>GU-69 design §6: an organization's address from <c>auth.application.public-url</c>.</summary>
public sealed class OrganizationAddressTests
{
    private static readonly Uri Dev = new("http://localhost:5173");
    private static readonly Uri Production = new("https://example.com");

    [Theory]
    [InlineData("http://localhost:5173", "localhost")]
    [InlineData("http://localhost:5173/", "localhost")]
    [InlineData("https://example.com", "example.com")]
    [InlineData(" https://Example.com ", "example.com")]
    public void ParsePublicUrl_AnOriginOnTheDefaultDomain_IsAccepted(string value, string defaultDomain)
        => OrganizationAddress.ParsePublicUrl(value, defaultDomain).Should().NotBeNull();

    [Theory]
    [InlineData(null, "example.com")]
    [InlineData("", "example.com")]
    [InlineData("example.com", "example.com")]
    [InlineData("ftp://example.com", "example.com")]
    [InlineData("https://example.com/app", "example.com")]
    [InlineData("https://example.com/?a=1", "example.com")]
    [InlineData("https://user@example.com", "example.com")]
    [InlineData("https://other.com", "example.com")]
    [InlineData("https://example.com", null)]
    public void ParsePublicUrl_AnythingElse_IsRefused(string? value, string? defaultDomain)
        => OrganizationAddress.ParsePublicUrl(value, defaultDomain).Should().BeNull();

    [Fact]
    public void OriginOf_KeepsSchemeAndPort_AndPutsTheSlugBeforeTheHost()
    {
        OrganizationAddress.OriginOf(Dev, "acme").Should().Be("http://acme.localhost:5173");
        OrganizationAddress.OriginOf(Production, "acme").Should().Be("https://acme.example.com");
    }

    [Fact]
    public void CallbackAndPostLogout_AreOnTheOrganizationsOrigin()
    {
        var origin = OrganizationAddress.OriginOf(Dev, "acme");

        OrganizationAddress.CallbackOf(origin, "/auth/callback").Should().Be("http://acme.localhost:5173/auth/callback");
        OrganizationAddress.CallbackOf(origin, "auth/callback").Should().Be("http://acme.localhost:5173/auth/callback");
        OrganizationAddress.PostLogoutOf(origin).Should().Be("http://acme.localhost:5173/");
    }

    [Theory]
    [InlineData("http://localhost:5173/invite/{token}", "http://acme.localhost:5173/invite/{token}")]
    [InlineData("http://localhost:5173/invite/{token}?org=x", "http://acme.localhost:5173/invite/{token}?org=x")]
    [InlineData("http://LOCALHOST:5173/invite/{token}", "http://acme.localhost:5173/invite/{token}")]
    public void AcceptUrlOf_OnThePublicOrigin_MovesToTheOrganizationsOrigin(string template, string expected)
        => OrganizationAddress.AcceptUrlOf(template, Dev, "acme").Should().Be(expected);

    [Theory]
    [InlineData("https://invite.example.net/{token}")]
    [InlineData("http://localhost:5000/invite/{token}")]
    [InlineData("not a url {token}")]
    public void AcceptUrlOf_OnAnotherOrigin_IsLeftAsItIs(string template)
        => OrganizationAddress.AcceptUrlOf(template, Dev, "acme").Should().Be(template);

    [Fact]
    public void AcceptUrlOf_DefaultPortSpelledOut_StillMoves()
        => OrganizationAddress.AcceptUrlOf("https://example.com:443/invite/{token}", Production, "acme")
            .Should().Be("https://acme.example.com/invite/{token}");
}
