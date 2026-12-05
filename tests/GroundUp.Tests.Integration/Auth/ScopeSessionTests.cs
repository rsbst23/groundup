using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Sample.Data;
using GroundUp.Sample.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// The session's current scope over HTTP (GU-105 task 4): <c>POST /auth/set-scope</c> into a sample
/// workspace, back to the tenant with set-tenant, refresh keeping <c>scp</c>, the <c>/auth/me</c> scope
/// and the <c>/auth/me/scopes</c> picker list. Interim rule: an Active membership in the owning tenant.
/// </summary>
[Collection("AuthFlow")]
public sealed class ScopeSessionTests : AuthFlowTestBase
{
    public ScopeSessionTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task SetScope_IntoAWorkspace_IssuesTidAndScp_AndMeShowsTheWorkspaceAndItsChain()
    {
        // Arrange
        var (userId, tenantId, token) = await SeedMemberAsync("Scope Corp");
        var workspaceId = await SeedWorkspaceAsync(tenantId, "Case Alpha");

        // Act: the browser path (cookie and CSRF)
        var request = await CreateCookieRequestWithCsrfAsync(HttpMethod.Post, "/auth/set-scope", token);
        request.Content = JsonContent.Create(new { levelKey = "workspace", scopeId = workspaceId });
        var response = await Client.SendAsync(request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var newToken = ExtractAuthCookie(response);
        newToken.Should().NotBeNullOrEmpty();
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(newToken);
        jwt.Claims.Single(c => c.Type == "tid").Value.Should().Be(tenantId.ToString());
        jwt.Claims.Single(c => c.Type == "scp").Value.Should().Be($"workspace:{workspaceId}");
        jwt.Claims.Single(c => c.Type == "sub").Value.Should().Be(userId.ToString());

        using var me = await GetMeAsync(newToken!);
        var scope = me.RootElement.GetProperty("scope");
        scope.GetProperty("levelKey").GetString().Should().Be("workspace");
        scope.GetProperty("scopeId").GetGuid().Should().Be(workspaceId);
        scope.GetProperty("name").GetString().Should().Be("Case Alpha");
        var chain = scope.GetProperty("chain").EnumerateArray().ToList();
        chain.Select(n => n.GetProperty("levelKey").GetString()).Should().Equal("tenant", "system");
        chain[0].GetProperty("scopeId").GetGuid().Should().Be(tenantId);
        chain[0].GetProperty("name").GetString().Should().Be("Scope Corp");
    }

    [Fact]
    public async Task SetTenant_FromAWorkspace_ClearsScp_AndMeShowsTheTenant()
    {
        // Arrange
        var (userId, tenantId, _) = await SeedMemberAsync("Back Corp");
        var workspaceId = await SeedWorkspaceAsync(tenantId, "Case Beta");
        var inWorkspace = TokenFor(userId, tenantId, $"workspace:{workspaceId}");

        // Act
        var request = CreateBearerRequest(HttpMethod.Post, "/auth/set-tenant", inWorkspace);
        request.Content = JsonContent.Create(new { tenantId });
        var response = await Client.SendAsync(request);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var newToken = ExtractAuthCookie(response)!;
        new JwtSecurityTokenHandler().ReadJwtToken(newToken).Claims.Should().NotContain(c => c.Type == "scp");

        using var me = await GetMeAsync(newToken);
        var scope = me.RootElement.GetProperty("scope");
        scope.GetProperty("levelKey").GetString().Should().Be("tenant");
        scope.GetProperty("scopeId").GetGuid().Should().Be(tenantId);
    }

    [Fact]
    public async Task SetScope_UnknownWorkspace_Returns404()
    {
        var (_, _, token) = await SeedMemberAsync("Unknown Corp");

        var response = await SetScopeAsync(token, "workspace", Guid.NewGuid());

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        ExtractAuthCookie(response).Should().BeNull();
    }

    [Fact]
    public async Task SetScope_WorkspaceOfAnotherTenant_Returns403()
    {
        // Arrange: the user is a member of their own tenant only
        var (_, _, token) = await SeedMemberAsync("Home Corp");
        var foreignTenantId = await SeedTenantAsync("Foreign Corp", $"foreign-{Suffix()}");
        var foreignWorkspaceId = await SeedWorkspaceAsync(foreignTenantId, "Their Case");

        // Act
        var response = await SetScopeAsync(token, "workspace", foreignWorkspaceId);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        ExtractAuthCookie(response).Should().BeNull();
    }

    [Fact]
    public async Task SetScope_SystemScope_Returns400()
    {
        var (_, _, token) = await SeedMemberAsync("System Corp");

        var response = await SetScopeAsync(token, "system", GroundUp.Core.Scopes.ScopeIds.System);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Refresh_InAWorkspace_KeepsScp()
    {
        // Arrange
        var (userId, tenantId, _) = await SeedMemberAsync("Refresh Scope Corp");
        var workspaceId = await SeedWorkspaceAsync(tenantId, "Case Gamma");
        var inWorkspace = TokenFor(userId, tenantId, $"workspace:{workspaceId}");

        // Act
        var response = await Client.SendAsync(CreateBearerRequest(HttpMethod.Post, "/auth/refresh", inWorkspace));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(ExtractAuthCookie(response));
        jwt.Claims.Single(c => c.Type == "scp").Value.Should().Be($"workspace:{workspaceId}");
        jwt.Claims.Single(c => c.Type == "tid").Value.Should().Be(tenantId.ToString());
    }

    [Fact]
    public async Task Refresh_WorkspaceDeleted_DropsScp()
    {
        // Arrange
        var (userId, tenantId, _) = await SeedMemberAsync("Gone Scope Corp");
        var inWorkspace = TokenFor(userId, tenantId, $"workspace:{Guid.NewGuid()}");

        // Act
        var response = await Client.SendAsync(CreateBearerRequest(HttpMethod.Post, "/auth/refresh", inWorkspace));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        new JwtSecurityTokenHandler().ReadJwtToken(ExtractAuthCookie(response)).Claims
            .Should().NotContain(c => c.Type == "scp");
    }

    [Fact]
    public async Task MeScopes_ListsTheTenantsWorkspaces()
    {
        // Arrange
        var (_, tenantId, token) = await SeedMemberAsync("Picker Corp");
        var first = await SeedWorkspaceAsync(tenantId, "Case One");
        var second = await SeedWorkspaceAsync(tenantId, "Case Two");

        // Act
        var response = await Client.SendAsync(CreateBearerRequest(
            HttpMethod.Get, $"/auth/me/scopes?level=workspace&parent={tenantId}&pageSize=50", token));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        json.RootElement.GetProperty("totalRecords").GetInt32().Should().Be(2);
        json.RootElement.GetProperty("items").EnumerateArray()
            .Select(i => i.GetProperty("scopeId").GetGuid())
            .Should().BeEquivalentTo([first, second]);
    }

    [Fact]
    public async Task Me_TenantlessSession_ScopeIsNull()
    {
        var userId = await SeedUserAsync($"kc-tenantless-{Suffix()}", $"tenantless-{Suffix()}@example.com");

        using var me = await GetMeAsync(Fixture.GenerateTestToken(userId));

        me.RootElement.GetProperty("scope").ValueKind.Should().Be(JsonValueKind.Null);
    }

    // ── Helpers ─────────────────────────────────────────────────────────────

    private static string Suffix() => Guid.NewGuid().ToString("N")[..8];

    private async Task<(Guid UserId, Guid TenantId, string Token)> SeedMemberAsync(string tenantName)
    {
        var suffix = Suffix();
        var tenantId = await SeedTenantAsync(tenantName, $"scope-{suffix}");
        var userId = await SeedUserAsync($"kc-scope-{suffix}", $"scope-{suffix}@example.com");
        await SeedMembershipAsync(userId, tenantId);
        return (userId, tenantId, TokenFor(userId, tenantId));
    }

    private string TokenFor(Guid userId, Guid tenantId, string? scopeClaim = null)
    {
        var claims = new List<Claim>
        {
            new("auth_time", DateTimeOffset.UtcNow.AddMinutes(-5).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        };
        if (scopeClaim is not null)
        {
            claims.Add(new Claim("scp", scopeClaim));
        }

        return Fixture.GenerateTestToken(userId, tenantId, additionalClaims: claims);
    }

    private async Task<Guid> SeedWorkspaceAsync(Guid tenantId, string name)
    {
        var options = new DbContextOptionsBuilder<SampleDbContext>().UseNpgsql(Fixture.ConnectionString).Options;
        await using var context = new SampleDbContext(options);
        var project = new Project { Name = name, TenantId = tenantId, CreatedAt = DateTime.UtcNow };
        context.Projects.Add(project);
        await context.SaveChangesAsync();
        return project.Id;
    }

    private Task<HttpResponseMessage> SetScopeAsync(string token, string levelKey, Guid scopeId)
    {
        var request = CreateBearerRequest(HttpMethod.Post, "/auth/set-scope", token);
        request.Content = JsonContent.Create(new { levelKey, scopeId });
        return Client.SendAsync(request);
    }

    private async Task<JsonDocument> GetMeAsync(string token)
    {
        var response = await Client.SendAsync(CreateBearerRequest(HttpMethod.Get, "/auth/me", token));
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    }
}
