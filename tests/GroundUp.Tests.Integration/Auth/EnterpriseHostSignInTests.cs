using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-69 part 2, Requirements 1-3 (PR 1): sign-in on an enterprise organization's host through its own realm, the
/// host's own cookies kept apart from the shared session, sign-out and refresh there, and the flows the host does
/// not offer. The default domain is <see cref="AuthFlowTestFixture.TestDefaultDomain"/> (two labels), so the shared
/// cookie has a <c>Domain</c> and the browser would send it to the enterprise host too.
/// </summary>
[Collection("AuthFlow")]
public sealed class EnterpriseHostSignInTests : AuthFlowTestBase
{
    private const string EnterpriseCookie = "OrgAuthToken";
    private const string EnterpriseIdTokenCookie = "OrgIdToken";

    public EnterpriseHostSignInTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Callback_ActiveMemberOnEnterpriseHost_SignsInWithHostOnlyCookiesOfItsOwn()
    {
        var org = await SeedEnterpriseAsync();
        var sub = NewSub();
        var userId = await SeedUserAsync(sub, $"{sub}@example.com", realmName: org.Realm);
        await SeedMembershipAsync(userId, org.Id);

        var response = await CallbackOnAsync(org.Host, sub, org.Realm, org.Id);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var authCookie = SetCookie(response, EnterpriseCookie);
        authCookie.Should().NotBeNull();
        authCookie!.Should().NotContainEquivalentOf("domain=");
        SetCookie(response, EnterpriseIdTokenCookie).Should().NotBeNull().And.NotContainEquivalentOf("domain=");
        SetCookie(response, "AuthToken").Should().BeNull("the shared session is not touched");
        SetCookie(response, "IdToken").Should().BeNull();
    }

    [Fact]
    public async Task Callback_UnknownPersonOnEnterpriseHost_IsRefusedAndNoUserIsCreated()
    {
        var org = await SeedEnterpriseAsync();
        var sub = NewSub();

        var response = await CallbackOnAsync(org.Host, sub, org.Realm, org.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ParseErrorResponseAsync(response))!.ErrorCode.Should().Be(AuthErrorCodes.InvitationRequired);
        (await GetUserByExternalIdAsync(sub)).Should().BeNull();
        SetCookie(response, EnterpriseCookie).Should().BeNull();
    }

    [Fact]
    public async Task Callback_SharedRealmUserWithTheSameSub_IsNotUsedOnTheEnterpriseHost()
    {
        // Even a membership row of a shared-realm user (only possible with hand-edited data) does not let a sign-in
        // through the enterprise realm in: the enterprise realm's sub is another person
        var org = await SeedEnterpriseAsync();
        var sub = NewSub();
        var sharedUser = await SeedUserAsync(sub, $"{sub}@example.com");
        await SeedMembershipAsync(sharedUser, org.Id);

        var response = await CallbackOnAsync(org.Host, sub, org.Realm, org.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ParseErrorResponseAsync(response))!.ErrorCode.Should().Be(AuthErrorCodes.InvitationRequired);
    }

    [Fact]
    public async Task Callback_FlowThroughAnotherRealm_IsRefused()
    {
        var org = await SeedEnterpriseAsync();
        var sub = NewSub();
        var userId = await SeedUserAsync(sub, $"{sub}@example.com", realmName: org.Realm);
        await SeedMembershipAsync(userId, org.Id);

        var response = await CallbackOnAsync(org.Host, sub, realm: "org-someone-else", tenantId: org.Id);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ParseErrorResponseAsync(response))!.ErrorCode.Should().Be(AuthErrorCodes.WrongRealm);
    }

    [Fact]
    public async Task Me_SharedCookieSentToTheEnterpriseHost_IsIgnored()
    {
        var org = await SeedEnterpriseAsync();
        var sharedToken = await SignInOnSharedHostAsync();

        var request = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        request.Headers.Host = org.Host;
        request.Headers.Add("Cookie", $"AuthToken={sharedToken}");
        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_BothCookies_EachHostReadsItsOwn()
    {
        var org = await SeedEnterpriseAsync();
        var sharedToken = await SignInOnSharedHostAsync();
        var enterpriseToken = await SignInOnEnterpriseHostAsync(org);
        var cookies = $"AuthToken={sharedToken}; {EnterpriseCookie}={enterpriseToken}";

        var onEnterprise = await MeAsync(org.Host, cookies);
        var onShared = await MeAsync(host: null, cookies);

        onEnterprise.StatusCode.Should().Be(HttpStatusCode.OK);
        (await TenantIdOfAsync(onEnterprise)).Should().Be(org.Id);
        onShared.StatusCode.Should().Be(HttpStatusCode.OK);
        (await TenantIdOfAsync(onShared)).Should().NotBe(org.Id);
    }

    [Fact]
    public async Task Me_EnterpriseCookieOnTheSharedHost_IsIgnored()
    {
        var org = await SeedEnterpriseAsync();
        var enterpriseToken = await SignInOnEnterpriseHostAsync(org);

        var response = await MeAsync(host: null, $"{EnterpriseCookie}={enterpriseToken}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Logout_OnEnterpriseHost_EndsTheRealmsSessionAndClearsOnlyItsCookies()
    {
        var org = await SeedEnterpriseAsync();
        var enterpriseToken = await SignInOnEnterpriseHostAsync(org);

        var request = await CreateCookieRequestWithCsrfAsync(
            HttpMethod.Post, "/auth/logout", enterpriseToken, org.Host, EnterpriseCookie);
        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("logoutUrl").GetString().Should().Contain($"/realms/{org.Realm}/protocol/openid-connect/logout");
        SetCookie(response, EnterpriseCookie).Should().NotBeNull();
        SetCookie(response, EnterpriseIdTokenCookie).Should().NotBeNull();
        SetCookie(response, "AuthToken").Should().BeNull("the shared session stays signed in");
    }

    [Fact]
    public async Task Refresh_OnEnterpriseHost_WritesTheEnterpriseCookie()
    {
        var org = await SeedEnterpriseAsync();
        var enterpriseToken = await SignInOnEnterpriseHostAsync(org);

        var request = await CreateCookieRequestWithCsrfAsync(
            HttpMethod.Post, "/auth/refresh", enterpriseToken, org.Host, EnterpriseCookie);
        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookie(response, EnterpriseCookie).Should().NotBeNull().And.NotContainEquivalentOf("domain=");
        SetCookie(response, "AuthToken").Should().BeNull();
    }

    [Theory]
    [InlineData("/auth/login?system=true")]
    [InlineData("/auth/signup")]
    public async Task StartFlow_NotOfferedOnEnterpriseHost_Returns404(string url)
    {
        var org = await SeedEnterpriseAsync();

        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Host = org.Host;
        if (url == "/auth/signup")
        {
            request.Content = JsonContent(new { organizationName = "New Org" });
        }

        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private sealed record EnterpriseOrg(Guid Id, string Realm, string Host);

    private static string NewSub() => $"kc-ent-{Guid.NewGuid():N}";

    private async Task<EnterpriseOrg> SeedEnterpriseAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var slug = $"ent-{suffix}";
        var realm = $"org-{suffix}";
        var id = await SeedTenantAsync("Enterprise Inc", slug, TenantType.Enterprise, realm);
        return new EnterpriseOrg(id, realm, $"{slug}.{AuthFlowTestFixture.TestDefaultDomain}");
    }

    private async Task<HttpResponseMessage> CallbackOnAsync(string? host, string sub, string? realm, Guid? tenantId)
    {
        var flowState = await CreatePendingFlowStateAsync(FlowType.Login, tenantId: tenantId, realm: realm);
        SetupFullSuccessfulCallback(sub, flowState.Nonce, $"{sub}@example.com");
        var request = CreateCallbackRequest("auth-code", flowState.StateToken);
        if (host is not null)
        {
            request.Headers.Host = host;
        }

        return await Client.SendAsync(request);
    }

    private async Task<string> SignInOnEnterpriseHostAsync(EnterpriseOrg org)
    {
        var sub = NewSub();
        var userId = await SeedUserAsync(sub, $"{sub}@example.com", realmName: org.Realm);
        await SeedMembershipAsync(userId, org.Id);
        var response = await CallbackOnAsync(org.Host, sub, org.Realm, org.Id);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return ExtractCookieValue(response, EnterpriseCookie)!;
    }

    private async Task<string> SignInOnSharedHostAsync()
    {
        var tenantId = await SeedTenantAsync("Shared Corp", $"shared-{Guid.NewGuid():N}");
        var sub = NewSub();
        var userId = await SeedUserAsync(sub, $"{sub}@example.com");
        await SeedMembershipAsync(userId, tenantId);
        var response = await CallbackOnAsync(host: null, sub, realm: null, tenantId: null);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        SetCookie(response, "AuthToken").Should().ContainEquivalentOf($"domain=.{AuthFlowTestFixture.TestDefaultDomain}");
        return ExtractAuthCookie(response)!;
    }

    private async Task<HttpResponseMessage> MeAsync(string? host, string cookies)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, "/auth/me");
        if (host is not null)
        {
            request.Headers.Host = host;
        }

        request.Headers.Add("Cookie", cookies);
        return await Client.SendAsync(request);
    }

    private static async Task<Guid?> TenantIdOfAsync(HttpResponseMessage response)
    {
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return json.RootElement.TryGetProperty("tenantId", out var tid) && tid.ValueKind == JsonValueKind.String
            ? Guid.Parse(tid.GetString()!)
            : null;
    }

    /// <summary>The whole <c>Set-Cookie</c> header for <paramref name="name"/> (with its attributes), or null.</summary>
    private static string? SetCookie(HttpResponseMessage response, string name)
        => response.Headers.TryGetValues("Set-Cookie", out var cookies)
            ? cookies.FirstOrDefault(c => c.StartsWith($"{name}=", StringComparison.Ordinal))
            : null;

    private static StringContent JsonContent(object body)
        => new(JsonSerializer.Serialize(body), System.Text.Encoding.UTF8, "application/json");
}
