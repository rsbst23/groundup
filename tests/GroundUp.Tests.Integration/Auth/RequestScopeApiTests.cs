using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GroundUp.Auth.Api.Middleware;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Core;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-112 through the sample app: each request names its scope in <c>X-GroundUp-Scope</c>, so one
/// token works in two workspaces, or two organizations, side by side (two browser tabs).
/// </summary>
[Collection("AuthFlow")]
public sealed class RequestScopeApiTests : AdminApiTestBase
{
    private const string Header = RequestScopeResolutionMiddleware.HeaderName;

    public RequestScopeApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Members_TwoWorkspacesOneToken_EachRequestListsItsWorkspace()
    {
        var org = await SeedOrganizationAsync();
        var caseA = await CreateWorkspaceAsync(org, "Case A");
        var caseB = await CreateWorkspaceAsync(org, "Case B");
        (await SendInAsync(HttpMethod.Post, "/api/members", org.AdminToken, caseA, new { userId = org.MemberId }))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var inA = await MemberIdsAsync(await SendInAsync(HttpMethod.Get, "/api/members", org.AdminToken, caseA));
        var inB = await MemberIdsAsync(await SendInAsync(HttpMethod.Get, "/api/members", org.AdminToken, caseB));

        inA.Should().Contain([org.AdminId, org.MemberId]);
        inB.Should().Contain(org.AdminId).And.NotContain(org.MemberId);
    }

    [Fact]
    public async Task Me_TwoOrganizationsOneToken_EachRequestDescribesItsScope()
    {
        var first = await SeedOrganizationAsync();
        var second = await SeedOrganizationAsync();
        await SeedMembershipAsync(first.AdminId, second.TenantId);
        await AssignRoleToUserAsync(first.AdminId, second.AdminRoleId, second.TenantId);

        var byDefault = await DataOrBodyAsync(await SendInAsync(HttpMethod.Get, "/auth/me", first.AdminToken, null));
        var inSecond = await DataOrBodyAsync(await SendInAsync(HttpMethod.Get, "/auth/me", first.AdminToken, TenantScope(second)));
        var secondMembers = await MemberIdsAsync(
            await SendInAsync(HttpMethod.Get, "/api/members", first.AdminToken, TenantScope(second)));

        byDefault.GetProperty("tenantId").GetGuid().Should().Be(first.TenantId);
        inSecond.GetProperty("tenantId").GetGuid().Should().Be(second.TenantId);
        inSecond.GetProperty("scope").GetProperty("scopeId").GetGuid().Should().Be(second.TenantId);
        inSecond.GetProperty("scope").GetProperty("levelKey").GetString().Should().Be("tenant");
        secondMembers.Should().Contain(second.MemberId).And.NotContain(first.MemberId);
    }

    [Fact]
    public async Task Header_ScopeNotAllowedOrUnknown_SameNotFound()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();

        var notAllowed = await SendInAsync(HttpMethod.Get, "/api/members", org.AdminToken, TenantScope(other));
        var unknown = await SendInAsync(HttpMethod.Get, "/api/members", org.AdminToken, $"workspace:{Guid.NewGuid()}");

        notAllowed.StatusCode.Should().Be(HttpStatusCode.NotFound);
        unknown.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await ErrorCodeAsync(notAllowed)).Should().Be(AuthErrorCodes.ScopeNotFound);
        (await notAllowed.Content.ReadAsStringAsync()).Should().Be(await unknown.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("tenant")]
    [InlineData("tenant:not-a-guid")]
    [InlineData(":00000000-0000-0000-0000-000000000000")]
    public async Task Header_Malformed_BadRequest(string header)
    {
        var org = await SeedOrganizationAsync();

        var response = await SendInAsync(HttpMethod.Get, "/api/members", org.AdminToken, header);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.InvalidScope);
    }

    [Fact]
    public async Task Header_AccessRemoved_NextRequestNotFound()
    {
        var org = await SeedOrganizationAsync();
        var caseA = await CreateWorkspaceAsync(org, "Case A");
        (await SendInAsync(HttpMethod.Post, "/api/members", org.AdminToken, caseA, new { userId = org.MemberId }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await SendInAsync(HttpMethod.Get, "/auth/me", org.MemberToken, caseA)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await SendInAsync(HttpMethod.Delete, $"/api/members/{org.MemberId}", org.AdminToken, caseA))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var after = await SendInAsync(HttpMethod.Get, "/auth/me", org.MemberToken, caseA);

        after.StatusCode.Should().Be(HttpStatusCode.NotFound, "the entry cache must not outlive the membership");
        (await SendInAsync(HttpMethod.Get, "/auth/me", org.MemberToken, null)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Header_AnotherOrganizationRevokedTheSession_Unauthorized()
    {
        var first = await SeedOrganizationAsync();
        var second = await SeedOrganizationAsync();
        await SeedMembershipAsync(first.AdminId, second.TenantId);
        using (var scope = Fixture.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<ITokenRevocationStore>()
                .RevokeTenantAccessAsync(first.AdminId, second.TenantId);
        }

        var inSecond = await SendInAsync(HttpMethod.Get, "/auth/me", first.AdminToken, TenantScope(second));
        var inFirst = await SendInAsync(HttpMethod.Get, "/auth/me", first.AdminToken, TenantScope(first));

        inSecond.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        inFirst.StatusCode.Should().Be(HttpStatusCode.OK, "the token's own organization did not revoke it");
    }

    [Fact]
    public async Task Header_EnterpriseOrganization_ReauthRequired()
    {
        var org = await SeedOrganizationAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var enterprise = await SeedTenantAsync($"Enterprise {suffix}", $"ent-{suffix}", TenantType.Enterprise, $"realm-{suffix}");
        await SeedMembershipAsync(org.AdminId, enterprise);

        var response = await SendInAsync(HttpMethod.Get, "/auth/me", org.AdminToken, $"tenant:{enterprise}");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await ErrorCodeAsync(response)).Should().Be(ErrorCodes.ReauthRequired);
    }

    [Fact]
    public async Task Header_ScopeOfAnotherOrganizationThanTheHost_Forbidden()
    {
        var first = await SeedOrganizationAsync();
        var second = await SeedOrganizationAsync();
        await SeedMembershipAsync(first.AdminId, second.TenantId);
        var host = $"admin-org-{first.Suffix}.{AuthFlowTestFixture.TestDefaultDomain}";

        var request = CreateBearerRequest(HttpMethod.Get, "/api/members", first.AdminToken);
        request.Headers.Host = host;
        request.Headers.Add(Header, TenantScope(second));
        var mismatch = await Client.SendAsync(request);
        var matching = CreateBearerRequest(HttpMethod.Get, "/api/members", first.AdminToken);
        matching.Headers.Host = host;
        matching.Headers.Add(Header, TenantScope(first));

        mismatch.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await Client.SendAsync(matching)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/auth/me/tenants")]
    [InlineData("/auth/csrf")]
    [InlineData("/setup/status")]
    public async Task Header_OnAuthAndSetupPaths_Ignored(string path)
    {
        var org = await SeedOrganizationAsync();

        var response = await SendInAsync(HttpMethod.Get, path, org.AdminToken, "not a scope");

        response.StatusCode.Should().NotBe(HttpStatusCode.BadRequest);
        response.StatusCode.Should().NotBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Responses_ReferrerPolicy_SameOrigin()
    {
        var org = await SeedOrganizationAsync();

        var ok = await SendInAsync(HttpMethod.Get, "/auth/me", org.AdminToken, null);
        var refused = await SendInAsync(HttpMethod.Get, "/api/members", org.AdminToken, "bogus");

        ok.Headers.GetValues("Referrer-Policy").Should().Equal("same-origin");
        refused.Headers.GetValues("Referrer-Policy").Should().Equal("same-origin");
    }

    // ── Helpers ───────────────────────────────────────────────────

    private static string TenantScope(Organization org) => $"tenant:{org.TenantId}";

    private Task<HttpResponseMessage> SendInAsync(HttpMethod method, string url, string token, string? scope, object? body = null)
    {
        var request = CreateBearerRequest(method, url, token);
        if (scope is not null)
        {
            request.Headers.Add(Header, scope);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return Client.SendAsync(request);
    }

    /// <summary>Creates a workspace in the organization (its admin becomes the workspace's Admin).</summary>
    /// <returns>The workspace's scope header value.</returns>
    private async Task<string> CreateWorkspaceAsync(Organization org, string name)
    {
        var created = await SendAsync(HttpMethod.Post, "/api/workspaces", org.AdminToken, new { name = $"{name} {org.Suffix}" });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        return $"workspace:{(await DataAsync(created)).GetProperty("id").GetGuid()}";
    }

    private static async Task<List<Guid>> MemberIdsAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("userId").GetGuid())
            .ToList();
    }

    /// <summary><c>/auth/me</c> answers with a plain object, not an OperationResult.</summary>
    private static async Task<System.Text.Json.JsonElement> DataOrBodyAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await BodyAsync(response);
    }
}
