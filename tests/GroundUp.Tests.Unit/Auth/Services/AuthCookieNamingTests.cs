using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-69 part 2, Requirement 2: each host's sign-in cookies.
/// </summary>
public sealed class AuthCookieNamingTests
{
    private static readonly TenantDto Standard = new(Guid.NewGuid(), "Acme", "acme", TenantType.Standard, OnboardingMode.InviteOnly, null, null, true);
    private static readonly TenantDto Enterprise = Standard with { TenantType = TenantType.Enterprise, Slug = "bigco", RealmName = "org-1" };

    [Fact]
    public void For_NoHostTenant_UsesTheSharedNames()
    {
        var names = AuthCookieNaming.For(null, new AuthOptions());

        names.Should().Be(new AuthCookieNames("AuthToken", "IdToken", HostOnly: false));
    }

    [Fact]
    public void For_StandardOrganizationsHost_UsesTheSharedNames()
    {
        AuthCookieNaming.For(Standard, new AuthOptions()).Should().Be(new AuthCookieNames("AuthToken", "IdToken", false));
    }

    [Fact]
    public void For_EnterpriseHostWithSecureCookies_UsesHostPrefixedNamesOfItsOwn()
    {
        AuthCookieNaming.For(Enterprise, new AuthOptions { CookieSecure = true })
            .Should().Be(new AuthCookieNames("__Host-OrgAuthToken", "__Host-OrgIdToken", HostOnly: true));
    }

    [Fact]
    public void For_EnterpriseHostOverPlainHttp_UsesNamesWithoutThePrefix()
    {
        // Browsers refuse __Host- cookies that are not Secure, so development (plain http) has no prefix
        AuthCookieNaming.For(Enterprise, new AuthOptions { CookieSecure = false })
            .Should().Be(new AuthCookieNames("OrgAuthToken", "OrgIdToken", HostOnly: true));
    }

    [Fact]
    public async Task Writer_OnEnterpriseHost_WritesHostOnlyCookiesWithTheirOwnNames()
    {
        var settings = Substitute.For<ISettingsService>();
        settings.GetAsync<string>("auth.application.default-domain", Arg.Any<CancellationToken>())
            .Returns(OperationResult<string>.Ok("sampleapp.com"));
        var writer = new AuthCookieWriter(settings, Options.Create(new AuthOptions { CookieSecure = true }),
            new HostResolvedTenant { Tenant = Enterprise });
        var context = new DefaultHttpContext();

        await writer.WriteAuthCookieAsync(context, "token");
        await writer.WriteIdTokenCookieAsync(context, "id-token");

        var cookies = context.Response.Headers.SetCookie.ToArray();
        cookies.Should().HaveCount(2);
        cookies.Should().Contain(c => c!.StartsWith("__Host-OrgAuthToken=token") && c.Contains("path=/") && c.Contains("secure"));
        cookies.Should().Contain(c => c!.StartsWith("__Host-OrgIdToken=id-token"));
        cookies.Should().NotContain(c => c!.Contains("domain="));
    }

    [Fact]
    public async Task Writer_OnSharedHost_KeepsTheParentDomainCookie()
    {
        var settings = Substitute.For<ISettingsService>();
        settings.GetAsync<string>("auth.application.default-domain", Arg.Any<CancellationToken>())
            .Returns(OperationResult<string>.Ok("sampleapp.com"));
        var writer = new AuthCookieWriter(settings, Options.Create(new AuthOptions()), new HostResolvedTenant { Tenant = Standard });
        var context = new DefaultHttpContext();

        await writer.WriteAuthCookieAsync(context, "token");

        context.Response.Headers.SetCookie.ToString().Should().StartWith("AuthToken=token").And.Contain("domain=.sampleapp.com");
    }

    [Theory]
    [InlineData("AuthToken", "IdToken", "AuthToken", "OrgIdToken")]
    [InlineData("AuthToken", "IdToken", "OrgAuthToken", "idtoken")]
    [InlineData("AuthToken", "IdToken", "", "OrgIdToken")]
    [InlineData("AuthToken", "IdToken", "Same", "Same")]
    public void ValidateCookieNames_EmptyOrRepeatedName_Throws(string token, string idToken, string orgToken, string orgIdToken)
    {
        var options = new AuthOptions
        {
            CookieName = token,
            IdTokenCookieName = idToken,
            EnterpriseCookieName = orgToken,
            EnterpriseIdTokenCookieName = orgIdToken
        };

        var act = () => AuthCookieStartupValidator.ValidateCookieNames(options);

        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void ValidateCookieNames_Defaults_Pass()
    {
        var act = () => AuthCookieStartupValidator.ValidateCookieNames(new AuthOptions());

        act.Should().NotThrow();
    }
}
