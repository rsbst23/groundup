using System.Text.Json.Nodes;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Keycloak;
using GroundUp.Services.Setup.Keycloak;

namespace GroundUp.Tests.Unit.Auth.Keycloak;

/// <summary>
/// GU-69: enterprise realm names, and the representations the provisioner sends (the Keycloak integration tests
/// read them back from a real Keycloak).
/// </summary>
public sealed class EnterpriseRealmProvisioningTests
{
    private static readonly EnterpriseRealmSettings Settings = new(15, new RealmSessionSpec(900, 28800, 900));

    [Fact]
    public void For_IsOrgAndTheIdInHex_AndIsAnEnterpriseRealm()
    {
        var id = Guid.Parse("01a28774-f0a0-704a-a21f-1dc9fc58cf7f");

        var name = EnterpriseRealmNames.For(id);

        name.Should().Be("org-01a28774f0a0704aa21f1dc9fc58cf7f");
        EnterpriseRealmNames.IsEnterpriseRealm(name).Should().BeTrue();
    }

    [Fact]
    public void For_ItsAdminClientInMaster_IsOneTheWizardKeepsRolesFor()
    {
        // The wizard step keeps the provisioning client's roles on these clients only; the two rules must agree
        var name = EnterpriseRealmNames.For(Guid.NewGuid());

        KeycloakAdminHttpClient.IsEnterpriseRealmAdminClient($"{name}-realm").Should().BeTrue();
        KeycloakAdminHttpClient.IsEnterpriseRealmAdminClient("project-tracker-realm").Should().BeFalse();
        KeycloakAdminHttpClient.IsEnterpriseRealmAdminClient("master-realm").Should().BeFalse();
    }

    [Theory]
    [InlineData("master")]
    [InlineData("project-tracker")]
    [InlineData("org-acme")]
    [InlineData("org-01A28774F0A0704AA21F1DC9FC58CF7F")]
    [InlineData("org-01a28774f0a0704aa21f1dc9fc58cf7")]
    [InlineData(null)]
    public void IsEnterpriseRealm_AnythingElse_IsNot(string? realmName)
        => EnterpriseRealmNames.IsEnterpriseRealm(realmName).Should().BeFalse();

    [Fact]
    public void PasswordPolicy_LengthNoUsernameNoEmailNoReuse_NoCompositionRules()
        => KeycloakIdentityProviderProvisioner.PasswordPolicy(8)
            .Should().Be("length(8) and notUsername and notEmail and passwordHistory(5)");

    [Fact]
    public void BuildRealm_LoginThemeGiven_IsTheRealmsLoginTheme()
    {
        var realm = KeycloakIdentityProviderProvisioner.BuildRealm(
            new EnterpriseRealmSpec(EnterpriseRealmNames.For(Guid.NewGuid()), "Acme", Settings), null, " project-tracker ");

        realm["loginTheme"]!.GetValue<string>().Should().Be("project-tracker");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BuildRealm_NoLoginTheme_LeavesKeycloaksOwn(string? loginTheme)
    {
        var realm = KeycloakIdentityProviderProvisioner.BuildRealm(
            new EnterpriseRealmSpec(EnterpriseRealmNames.For(Guid.NewGuid()), "Acme", Settings), null, loginTheme);

        realm.ContainsKey("loginTheme").Should().BeFalse();
    }

    [Fact]
    public void BuildRealm_SmtpPasswordGiven_IsSet()
    {
        var realm = KeycloakIdentityProviderProvisioner.BuildRealm(
            new EnterpriseRealmSpec(EnterpriseRealmNames.For(Guid.NewGuid()), "Acme", Settings, SmtpPassword: "pw"),
            new JsonObject { ["host"] = "smtp.example.test", ["auth"] = "true" });

        realm["smtpServer"]!["password"]!.GetValue<string>().Should().Be("pw");
        realm["registrationAllowed"]!.GetValue<bool>().Should().BeTrue();
        realm["verifyEmail"]!.GetValue<bool>().Should().BeTrue();
        realm["ssoSessionMaxLifespan"]!.GetValue<int>().Should().Be(28800, "Keycloak's field name, not ssoSessionMaxLifetime");
    }

    [Fact]
    public void BuildRealm_NoSmtp_HasNoSmtpServer()
    {
        var realm = KeycloakIdentityProviderProvisioner.BuildRealm(
            new EnterpriseRealmSpec(EnterpriseRealmNames.For(Guid.NewGuid()), "Acme", Settings, SmtpPassword: "pw"), smtpServer: null);

        realm.ContainsKey("smtpServer").Should().BeFalse();
    }

    [Fact]
    public void BuildAppClient_ConfidentialSignedJwt_PkceStandardFlowOnly_ExactAddresses()
    {
        var key = new JsonWebKeyDto("EC", "kid-1", "ES256", Crv: "P-256", X: "x", Y: "y");
        var client = KeycloakIdentityProviderProvisioner.BuildAppClient(new AppClientSpec(
            "app", ["http://acme.localhost:5173/auth/callback"], ["http://acme.localhost:5173/"], ["http://acme.localhost:5173"], [key]));
        // GU-143: the API authenticates with its published keys, inline; no secret, no JWKS URL
        client["publicClient"]!.GetValue<bool>().Should().BeFalse();
        client["clientAuthenticatorType"]!.GetValue<string>().Should().Be("client-jwt");
        client["attributes"]!["use.jwks.string"]!.GetValue<string>().Should().Be("true");
        client["attributes"]!["use.jwks.url"]!.GetValue<string>().Should().Be("false");
        client["attributes"]!["jwks.string"]!.GetValue<string>().Should().Be("""{"keys":[{"kty":"EC","kid":"kid-1","alg":"ES256","crv":"P-256","x":"x","y":"y","use":"sig"}]}""");
        client["attributes"]!.AsObject().ContainsKey("token.endpoint.auth.signing.alg").Should().BeFalse("both algorithms work during a switch");
        client.ContainsKey("secret").Should().BeFalse();

        client["standardFlowEnabled"]!.GetValue<bool>().Should().BeTrue();
        client["implicitFlowEnabled"]!.GetValue<bool>().Should().BeFalse();
        client["directAccessGrantsEnabled"]!.GetValue<bool>().Should().BeFalse();
        client["attributes"]!["pkce.code.challenge.method"]!.GetValue<string>().Should().Be("S256");
        client["attributes"]!["require.pushed.authorization.requests"]!.GetValue<string>().Should().Be("true", "every sign-in goes through PAR");
        client["redirectUris"]!.AsArray().Select(u => u!.GetValue<string>()).Should().Equal("http://acme.localhost:5173/auth/callback");
    }
}
