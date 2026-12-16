using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Api.Middleware;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Entities.Settings;
using GroundUp.Core.Enums;
using GroundUp.Core.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Services.Settings;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-91 task 1: settings rights over the scope hierarchy, through the sample app. A right at the
/// scope, a "below" right held above it, a Deny at the scope beating a right above, read-only above
/// the request's scope, and a child organization through role inheritance. Each request names its
/// scope (GU-112).
/// </summary>
[Collection("AuthFlow")]
public sealed class SettingsScopedAuthorizationTests : AdminApiTestBase, IAsyncLifetime
{
    private const string Key = "test.settings.scoped-authorization";
    private const string Header = RequestScopeResolutionMiddleware.HeaderName;

    private readonly List<Guid> _writtenValueIds = [];
    private Guid _tenantLevelId;
    private Guid _teamLevelId;

    public SettingsScopedAuthorizationTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    public async Task InitializeAsync()
    {
        using var scope = Fixture.Services.CreateScope();
        var ensured = await Unrestricted(scope.ServiceProvider).EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key, SettingDataType.Int, "1", "Scoped authorization probe", null, null,
            "test.settings", "Test settings", [ScopeLevelKeys.System, ScopeLevelKeys.Tenant, "team"]));
        ensured.Success.Should().BeTrue(ensured.Message);
        _tenantLevelId = TestLevels.TenantId;
    }

    public async Task DisposeAsync()
    {
        using var scope = Fixture.Services.CreateScope();
        var settings = Unrestricted(scope.ServiceProvider);
        var db = scope.ServiceProvider.GetRequiredService<GroundUpDbContext>();
        foreach (var id in _writtenValueIds.Distinct())
        {
            if (await db.Set<SettingValue>().AnyAsync(v => v.Id == id))
            {
                await settings.DeleteValueAsync(id);
            }
        }
    }

    [Fact]
    public async Task TenantAdmin_TeamValueFromTheTeam_Succeeds()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org);

        var response = await PutAsync(org.AdminToken, team, _teamLevelId, team.ScopeId, "5");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TenantAdmin_TenantValueFromATeam_ForbiddenAboveTheRequestScope()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org);

        var fromTeam = await PutAsync(org.AdminToken, team, _tenantLevelId, org.TenantId, "5");
        var fromTenant = await PutAsync(org.AdminToken, TenantScope(org), _tenantLevelId, org.TenantId, "5");

        fromTeam.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        fromTenant.StatusCode.Should().Be(HttpStatusCode.OK, await fromTenant.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ManageAtTheTeamOnly_TeamAllowedTenantRefused()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org);
        await AddToTeamAsync(org, team, org.MemberId);
        var role = await RoleWithKeysAsync(org, "team", PermissionEffect.Allow, PermissionKeysAuth.SettingsUpdate);
        await GrantAtTeamAsync(org, team, org.MemberId, role);

        var atTeam = await PutAsync(org.MemberToken, team, _teamLevelId, team.ScopeId, "6");
        var atTenant = await PutAsync(org.MemberToken, TenantScope(org), _tenantLevelId, org.TenantId, "6");

        atTeam.StatusCode.Should().Be(HttpStatusCode.OK, await atTeam.Content.ReadAsStringAsync());
        atTenant.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task UpdateRightAlone_SetsAValueButCannotClearIt()
    {
        // GU-118: an empty value clears, and clearing is the delete right, never implied by update
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org);
        await AddToTeamAsync(org, team, org.MemberId);
        var role = await RoleWithKeysAsync(org, "team", PermissionEffect.Allow, PermissionKeysAuth.SettingsUpdate);
        await GrantAtTeamAsync(org, team, org.MemberId, role);

        var set = await PutAsync(org.MemberToken, team, _teamLevelId, team.ScopeId, "6");
        var clear = await PutAsync(org.MemberToken, team, _teamLevelId, team.ScopeId, "");

        set.StatusCode.Should().Be(HttpStatusCode.OK, await set.Content.ReadAsStringAsync());
        clear.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task DeleteRightAlone_ClearsAValueButCannotSetOne()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org);
        await AddToTeamAsync(org, team, org.MemberId);
        var role = await RoleWithKeysAsync(org, "team", PermissionEffect.Allow, PermissionKeysAuth.SettingsDelete);
        await GrantAtTeamAsync(org, team, org.MemberId, role);

        var set = await PutAsync(org.MemberToken, team, _teamLevelId, team.ScopeId, "6");
        var clear = await PutAsync(org.MemberToken, team, _teamLevelId, team.ScopeId, "");

        set.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        clear.StatusCode.Should().Be(HttpStatusCode.OK, await clear.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ManageBelowAtTheTenant_EveryTeam_ExceptOneWithADeny()
    {
        var org = await SeedOrganizationAsync();
        var caseA = await CreateTeamAsync(org, "A");
        var caseB = await CreateTeamAsync(org, "B");
        await AddToTeamAsync(org, caseA, org.MemberId);
        await AddToTeamAsync(org, caseB, org.MemberId);
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.SettingsBelowUpdate);
        var deny = await RoleWithKeysAsync(org, "team", PermissionEffect.Deny, PermissionKeysAuth.SettingsUpdate);
        await GrantAtTeamAsync(org, caseB, org.MemberId, deny);

        var inA = await PutAsync(org.MemberToken, caseA, _teamLevelId, caseA.ScopeId, "7");
        var inB = await PutAsync(org.MemberToken, caseB, _teamLevelId, caseB.ScopeId, "7");
        var atTenant = await PutAsync(org.MemberToken, TenantScope(org), _tenantLevelId, org.TenantId, "7");

        inA.StatusCode.Should().Be(HttpStatusCode.OK, await inA.Content.ReadAsStringAsync());
        inB.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a Deny at the team beats the right held above");
        atTenant.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a below right does not count at the scope it is held at");
    }

    [Fact]
    public async Task ReadBelowAtTheTenant_ReadsInATeamNotAtTheTenant()
    {
        var org = await SeedOrganizationAsync();
        var team = await CreateTeamAsync(org);
        await AddToTeamAsync(org, team, org.MemberId);
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.SettingsBelowRead);

        var inTeam = await SendInAsync(HttpMethod.Get, "/api/settings", org.MemberToken, team);
        var atTenant = await SendInAsync(HttpMethod.Get, "/api/settings", org.MemberToken, TenantScope(org));
        var write = await PutAsync(org.MemberToken, team, _teamLevelId, team.ScopeId, "8");

        inTeam.StatusCode.Should().Be(HttpStatusCode.OK, await inTeam.Content.ReadAsStringAsync());
        atTenant.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(atTenant)).Should().Be("PERMISSION_REQUIRED");
        write.StatusCode.Should().Be(HttpStatusCode.Forbidden, "reading below is not changing");
    }

    [Fact]
    public async Task ParentTenantAdmin_ChildOrganizationValue_ThroughInheritance()
    {
        var parent = await SeedOrganizationAsync();
        var child = await SeedOrganizationAsync();
        await using (var context = Fixture.CreateAuthDbContext())
        {
            var tenant = await context.Tenants.SingleAsync(t => t.Id == child.TenantId);
            tenant.ParentTenantId = parent.TenantId;
            await context.SaveChangesAsync();
        }

        var response = await PutAsync(parent.AdminToken, TenantScope(child), _tenantLevelId, child.TenantId, "9");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    // ── Helpers ───────────────────────────────────────────────────

    private sealed record Scope(string Header, Guid ScopeId);

    private static Scope TenantScope(Organization org) => new($"tenant:{org.TenantId}", org.TenantId);

    private static ISettingsService Unrestricted(IServiceProvider provider)
        => ActivatorUtilities.CreateInstance<SettingsService>(provider, new AllowAllSettingsAuthorizer());

    private Task<HttpResponseMessage> SendInAsync(HttpMethod method, string url, string token, Scope scope, object? body = null)
    {
        var request = CreateBearerRequest(method, url, token);
        request.Headers.Add(Header, scope.Header);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> PutAsync(string token, Scope from, Guid levelId, Guid scopeId, string value)
    {
        var response = await SendInAsync(HttpMethod.Put, $"/api/settings/{Key}", token, from, new SetSettingValueDto(value, levelId, scopeId));
        if (response.IsSuccessStatusCode)
        {
            // Clearing (an empty value) answers with no value
            var data = await DataAsync(response);
            if (data.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                _writtenValueIds.Add(data.GetProperty("id").GetGuid());
            }
        }

        return response;
    }

    private async Task<Scope> CreateTeamAsync(Organization org, string name = "Case")
    {
        var created = await SendAsync(HttpMethod.Post, "/api/teams", org.AdminToken, new { name = $"{name} {org.Suffix}" });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var id = (await DataAsync(created)).GetProperty("id").GetGuid();
        if (_teamLevelId == Guid.Empty)
        {
            using var scope = Fixture.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GroundUpDbContext>();
            _teamLevelId = await db.Set<ScopeLevel>().Where(l => l.Key == "team").Select(l => l.Id).SingleAsync();
        }

        return new Scope($"team:{id}", id);
    }

    private async Task AddToTeamAsync(Organization org, Scope team, Guid userId)
    {
        var added = await SendInAsync(HttpMethod.Post, "/api/members", org.AdminToken, team, new { userId });
        added.StatusCode.Should().Be(HttpStatusCode.Created, await added.Content.ReadAsStringAsync());
    }

    /// <summary>A role for <paramref name="levelKey"/> made by the organization's admin, whose policy (seeded) holds the keys.</summary>
    private async Task<Guid> RoleWithKeysAsync(Organization org, string levelKey, PermissionEffect effect, params string[] keys)
    {
        var created = await SendAsync(HttpMethod.Post, "/api/roles", org.AdminToken,
            new { name = $"Settings {effect} {Guid.NewGuid():N}", assignableLevelKey = levelKey });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var roleId = (await DataAsync(created)).GetProperty("id").GetGuid();

        await using var context = Fixture.CreateAuthDbContext();
        var policy = new Policy { Name = $"Seeded {Guid.NewGuid():N}", OwnerLevelId = TestLevels.TenantId, OwnerScopeId = org.TenantId };
        context.Policies.Add(policy);
        foreach (var key in keys)
        {
            context.Set<PolicyPermission>().Add(new PolicyPermission { Policy = policy, PermissionId = await EnsurePermissionAsync(key), Effect = effect });
        }

        context.Set<RolePolicy>().Add(new RolePolicy { RoleId = roleId, Policy = policy });
        await context.SaveChangesAsync();
        return roleId;
    }

    private async Task GrantAtTeamAsync(Organization org, Scope team, Guid userId, Guid roleId)
    {
        var granted = await SendAsync(HttpMethod.Post,
            $"/api/members/{userId}/roles/{roleId}?level=team&scope={team.ScopeId}", org.AdminToken);
        granted.StatusCode.Should().Be(HttpStatusCode.Created, await granted.Content.ReadAsStringAsync());
    }
}
