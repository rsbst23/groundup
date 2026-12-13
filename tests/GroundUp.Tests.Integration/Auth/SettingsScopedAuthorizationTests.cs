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
    private Guid _workspaceLevelId;

    public SettingsScopedAuthorizationTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    public async Task InitializeAsync()
    {
        using var scope = Fixture.Services.CreateScope();
        var ensured = await Unrestricted(scope.ServiceProvider).EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
            Key, SettingDataType.Int, "1", "Scoped authorization probe", null, null,
            "test.settings", "Test settings", [ScopeLevelKeys.System, ScopeLevelKeys.Tenant, "workspace"]));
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
    public async Task TenantAdmin_WorkspaceValueFromTheWorkspace_Succeeds()
    {
        var org = await SeedOrganizationAsync();
        var workspace = await CreateWorkspaceAsync(org);

        var response = await PutAsync(org.AdminToken, workspace, _workspaceLevelId, workspace.ScopeId, "5");

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task TenantAdmin_TenantValueFromAWorkspace_ForbiddenAboveTheRequestScope()
    {
        var org = await SeedOrganizationAsync();
        var workspace = await CreateWorkspaceAsync(org);

        var fromWorkspace = await PutAsync(org.AdminToken, workspace, _tenantLevelId, org.TenantId, "5");
        var fromTenant = await PutAsync(org.AdminToken, TenantScope(org), _tenantLevelId, org.TenantId, "5");

        fromWorkspace.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        fromTenant.StatusCode.Should().Be(HttpStatusCode.OK, await fromTenant.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task ManageAtTheWorkspaceOnly_WorkspaceAllowedTenantRefused()
    {
        var org = await SeedOrganizationAsync();
        var workspace = await CreateWorkspaceAsync(org);
        await AddToWorkspaceAsync(org, workspace, org.MemberId);
        var role = await RoleWithKeysAsync(org, "workspace", PermissionEffect.Allow, PermissionKeysAuth.SettingsManage);
        await GrantAtWorkspaceAsync(org, workspace, org.MemberId, role);

        var atWorkspace = await PutAsync(org.MemberToken, workspace, _workspaceLevelId, workspace.ScopeId, "6");
        var atTenant = await PutAsync(org.MemberToken, TenantScope(org), _tenantLevelId, org.TenantId, "6");

        atWorkspace.StatusCode.Should().Be(HttpStatusCode.OK, await atWorkspace.Content.ReadAsStringAsync());
        atTenant.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ManageBelowAtTheTenant_EveryWorkspace_ExceptOneWithADeny()
    {
        var org = await SeedOrganizationAsync();
        var caseA = await CreateWorkspaceAsync(org, "A");
        var caseB = await CreateWorkspaceAsync(org, "B");
        await AddToWorkspaceAsync(org, caseA, org.MemberId);
        await AddToWorkspaceAsync(org, caseB, org.MemberId);
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.SettingsManageBelow);
        var deny = await RoleWithKeysAsync(org, "workspace", PermissionEffect.Deny, PermissionKeysAuth.SettingsManage);
        await GrantAtWorkspaceAsync(org, caseB, org.MemberId, deny);

        var inA = await PutAsync(org.MemberToken, caseA, _workspaceLevelId, caseA.ScopeId, "7");
        var inB = await PutAsync(org.MemberToken, caseB, _workspaceLevelId, caseB.ScopeId, "7");
        var atTenant = await PutAsync(org.MemberToken, TenantScope(org), _tenantLevelId, org.TenantId, "7");

        inA.StatusCode.Should().Be(HttpStatusCode.OK, await inA.Content.ReadAsStringAsync());
        inB.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a Deny at the workspace beats the right held above");
        atTenant.StatusCode.Should().Be(HttpStatusCode.Forbidden, "a below right does not count at the scope it is held at");
    }

    [Fact]
    public async Task ReadBelowAtTheTenant_ReadsInAWorkspaceNotAtTheTenant()
    {
        var org = await SeedOrganizationAsync();
        var workspace = await CreateWorkspaceAsync(org);
        await AddToWorkspaceAsync(org, workspace, org.MemberId);
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.SettingsReadBelow);

        var inWorkspace = await SendInAsync(HttpMethod.Get, "/api/settings", org.MemberToken, workspace);
        var atTenant = await SendInAsync(HttpMethod.Get, "/api/settings", org.MemberToken, TenantScope(org));
        var write = await PutAsync(org.MemberToken, workspace, _workspaceLevelId, workspace.ScopeId, "8");

        inWorkspace.StatusCode.Should().Be(HttpStatusCode.OK, await inWorkspace.Content.ReadAsStringAsync());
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
            _writtenValueIds.Add((await DataAsync(response)).GetProperty("id").GetGuid());
        }

        return response;
    }

    private async Task<Scope> CreateWorkspaceAsync(Organization org, string name = "Case")
    {
        var created = await SendAsync(HttpMethod.Post, "/api/workspaces", org.AdminToken, new { name = $"{name} {org.Suffix}" });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        var id = (await DataAsync(created)).GetProperty("id").GetGuid();
        if (_workspaceLevelId == Guid.Empty)
        {
            using var scope = Fixture.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<GroundUpDbContext>();
            _workspaceLevelId = await db.Set<ScopeLevel>().Where(l => l.Key == "workspace").Select(l => l.Id).SingleAsync();
        }

        return new Scope($"workspace:{id}", id);
    }

    private async Task AddToWorkspaceAsync(Organization org, Scope workspace, Guid userId)
    {
        var added = await SendInAsync(HttpMethod.Post, "/api/members", org.AdminToken, workspace, new { userId });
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

    private async Task GrantAtWorkspaceAsync(Organization org, Scope workspace, Guid userId, Guid roleId)
    {
        var granted = await SendAsync(HttpMethod.Post,
            $"/api/members/{userId}/roles/{roleId}?level=workspace&scope={workspace.ScopeId}", org.AdminToken);
        granted.StatusCode.Should().Be(HttpStatusCode.Created, await granted.Content.ReadAsStringAsync());
    }
}
