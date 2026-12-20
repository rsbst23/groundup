using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Api.Middleware;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-117 task 4: on an organization's own host, the host check serves that organization and the ones
/// under it (<c>acme.example.com/acme-west/…</c>), and a System Admin can still work at System there,
/// signing in through the shared realm (<c>/auth/login?system=true</c>).
/// </summary>
[Collection("AuthFlow")]
public sealed class SystemOnAnOrganizationsHostTests : TeamAccessTestBase
{
    public SystemOnAnOrganizationsHostTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    // ── The host check ───────────────────────────────────────────

    [Fact]
    public async Task HostCheck_AChildOrganizationOnItsParentsHost_Passes()
    {
        var org = await SeedOrganizationAsync();
        var child = await SeedChildOrganizationAsync(org);

        var response = await InScopeOnHostAsync($"tenant:{child}", org.AdminToken, org);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HostCheck_AnUnrelatedOrganizationOnTheHost_Refused()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var adminToken = await SystemAdminTokenAsync(org.Suffix);

        var response = await InScopeOnHostAsync($"tenant:{other.TenantId}", adminToken, org);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, "this host serves another organization");
        (await ErrorCodeAsync(response)).Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task HostCheck_ASystemAdminAtSystem_OnAnOrganizationsHost_Passes()
    {
        var org = await SeedOrganizationAsync();
        var adminToken = await SystemAdminTokenAsync(org.Suffix);

        var response = await InScopeOnHostAsync($"system:{ScopeIds.System}", adminToken, org);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task HostCheck_SomeoneElseAtSystem_Refused()
    {
        var org = await SeedOrganizationAsync();

        var response = await InScopeOnHostAsync($"system:{ScopeIds.System}", org.AdminToken, org);

        // The scope resolution refuses a scope the caller may not enter, as on any host (GU-112)
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── Signing in as a System Admin ─────────────────────────────

    [Fact]
    public async Task Login_OnAHostWhoseOrganizationHasARealm_GoesThroughThatRealm_AndTheSystemSignInIsNotThere()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var slug = $"realm-org-{suffix}";
        await SeedTenantAsync($"Realm Org {suffix}", slug, TenantType.Enterprise, realmName: $"realm-{suffix}");

        var normal = await StartLoginAsync("/auth/login", slug);
        var system = new HttpRequestMessage(HttpMethod.Post, "/auth/login?system=true");
        system.Headers.Host = $"{slug}.{AuthFlowTestFixture.TestDefaultDomain}";
        var systemResponse = await Client.SendAsync(system);

        normal.Realm.Should().Be($"realm-{suffix}", "an ordinary sign-in on this host goes through the organization's realm");
        systemResponse.StatusCode.Should().Be(HttpStatusCode.NotFound,
            "an enterprise organization's host offers its own sign-in only (GU-69 part 2); System Admins sign in on the shared host");
    }

    [Fact]
    public async Task Login_System_OnAStandardOrganizationsHost_UsesTheSharedRealm()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var slug = $"std-org-{suffix}";
        await SeedTenantAsync($"Std Org {suffix}", slug);

        var system = await StartLoginAsync("/auth/login?system=true", slug);

        system.FlowType.Should().Be(FlowType.SystemLogin);
        system.Realm.Should().BeNull("a System Admin signs in through the shared realm");
        system.TenantId.Should().BeNull();
    }

    [Fact]
    public async Task Callback_SystemSignIn_ASystemAdmin_ASessionWithNoOrganization()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var sub = $"kc-sysin-{suffix}";
        var userId = await SeedUserAsync(sub, $"sysin-{suffix}@example.com");
        await SeedSystemAdminAsync(userId);
        var state = await CreatePendingFlowStateAsync(FlowType.SystemLogin, returnUrl: "/system/admin/members");
        SetupFullSuccessfulCallback(sub, state.Nonce, $"sysin-{suffix}@example.com");

        var response = await Client.SendAsync(CreateCallbackRequest("auth-code-sysin", state.StateToken));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be("/system/admin/members?result=signed_in");
        var token = ExtractAuthCookie(response);
        token.Should().NotBeNullOrEmpty();
        Payload(token!).TryGetProperty("tid", out _).Should().BeFalse("the session has no organization");
    }

    [Fact]
    public async Task Callback_SystemSignIn_SomeoneElse_RefusedWithoutASession()
    {
        var org = await SeedOrganizationAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var sub = $"kc-notsys-{suffix}";
        var userId = await SeedUserAsync(sub, $"notsys-{suffix}@example.com");
        await SeedMembershipAsync(userId, org.TenantId);
        var state = await CreatePendingFlowStateAsync(FlowType.SystemLogin, returnUrl: "/system/admin/members");
        SetupFullSuccessfulCallback(sub, state.Nonce, $"notsys-{suffix}@example.com");

        var response = await Client.SendAsync(CreateCallbackRequest("auth-code-notsys", state.StateToken));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect);
        response.Headers.Location!.OriginalString.Should().Be($"/system/admin/members?error={AuthErrorCodes.SystemAdminRequired}");
        ExtractAuthCookie(response).Should().BeNullOrEmpty();
    }

    /// <summary><c>GET /api/scopes/levels</c> (any signed-in user) in a scope, on the organization's host.</summary>
    private Task<HttpResponseMessage> InScopeOnHostAsync(string scope, string token, Organization hostOrg)
    {
        var request = CreateBearerRequest(HttpMethod.Get, "/api/scopes/levels", token);
        request.Headers.Add(RequestScopeResolutionMiddleware.HeaderName, scope);
        request.Headers.Host = $"admin-org-{hostOrg.Suffix}.{AuthFlowTestFixture.TestDefaultDomain}";
        return Client.SendAsync(request);
    }

    /// <summary>Starts a sign-in on the organization's host and reads the flow state it stored.</summary>
    private async Task<AuthFlowState> StartLoginAsync(string url, string slug)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, url);
        request.Headers.Host = $"{slug}.{AuthFlowTestFixture.TestDefaultDomain}";
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var redirectUrl = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirectUrl").GetString()!;
        var stateToken = Fixture.PushedRequests.For(redirectUrl)["state"];
        await using var context = Fixture.CreateAuthDbContext();
        return await context.AuthFlowStates.AsNoTracking().SingleAsync(s => s.StateToken == stateToken);
    }

    private async Task<string> SystemAdminTokenAsync(string suffix)
    {
        var adminId = await SeedUserAsync($"kc-host-admin-{suffix}-{Guid.NewGuid():N}", $"host-admin-{suffix}-{Guid.NewGuid():N}@example.com");
        await SeedSystemAdminAsync(adminId);
        return Fixture.GenerateTestToken(adminId);
    }

    private async Task SeedSystemAdminAsync(Guid userId)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var systemAdminId = await context.Roles
            .Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.SystemAdmin)
            .Select(r => r.Id)
            .SingleAsync();
        context.Memberships.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Membership(userId, ScopeIds.System));
        context.UserRoles.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Assignment(userId, systemAdminId, ScopeIds.System));
        await context.SaveChangesAsync();
    }

    private static JsonElement Payload(string jwt)
    {
        var part = jwt.Split('.')[1].Replace('-', '+').Replace('_', '/');
        part = part.PadRight(part.Length + (4 - part.Length % 4) % 4, '=');
        return JsonDocument.Parse(Encoding.UTF8.GetString(Convert.FromBase64String(part))).RootElement;
    }
}
