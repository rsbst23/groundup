using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;

namespace ProjectTracker.Tests.Integration.Fixtures;

/// <summary>
/// Tests over HTTP in an organization of their own: a tenant with a Tenant Admin and a plain member,
/// seeded directly, each with a token for the tenant; JSON helpers.
/// </summary>
public abstract class OrganizationApiTestBase
{
    protected OrganizationApiTestBase(ProjectTrackerAuthFactory fixture)
    {
        Fixture = fixture;
        Client = fixture.CreateClient();
    }

    protected ProjectTrackerAuthFactory Fixture { get; }

    protected HttpClient Client { get; }

    /// <summary>A tenant with a Tenant Admin and a plain member.</summary>
    protected sealed record Organization(Guid TenantId, Guid AdminId, string AdminToken, Guid MemberId, string MemberToken, string Suffix);

    protected async Task<Organization> SeedOrganizationAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var tenantLevelId = await TenantLevelIdAsync();
        await using var context = Fixture.CreateAuthDbContext();

        var tenant = new Tenant { Name = $"Org {suffix}", Slug = $"org-{suffix}", TenantType = TenantType.Standard, OnboardingMode = OnboardingMode.InviteOnly, IsActive = true };
        context.Tenants.Add(tenant);
        var admin = new User { ExternalUserId = $"kc-admin-{suffix}", Email = $"admin-{suffix}@example.com", DisplayName = "Admin", IsActive = true };
        var member = new User { ExternalUserId = $"kc-member-{suffix}", Email = $"member-{suffix}@example.com", DisplayName = "Member", IsActive = true };
        context.Users.AddRange(admin, member);
        await context.SaveChangesAsync();

        context.Memberships.Add(new Membership { UserId = admin.Id, LevelId = tenantLevelId, ScopeId = tenant.Id, Status = MembershipStatus.Active });
        context.Memberships.Add(new Membership { UserId = member.Id, LevelId = tenantLevelId, ScopeId = tenant.Id, Status = MembershipStatus.Active });
        var tenantAdmin = await context.Roles.Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.TenantAdmin).Select(r => r.Id).SingleAsync();
        context.Set<UserRole>().Add(new UserRole { UserId = admin.Id, RoleId = tenantAdmin, LevelId = tenantLevelId, ScopeId = tenant.Id, Source = RoleAssignmentSource.Manual });
        await context.SaveChangesAsync();

        return new Organization(
            tenant.Id, admin.Id, Fixture.GenerateTestToken(admin.Id, tenant.Id),
            member.Id, Fixture.GenerateTestToken(member.Id, tenant.Id), suffix);
    }

    protected async Task<Guid> SeedUserAsync(string externalUserId, string email)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var user = new User { ExternalUserId = externalUserId, Email = email, DisplayName = "Test User", IsActive = true };
        context.Users.Add(user);
        await context.SaveChangesAsync();
        return user.Id;
    }

    protected Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return Client.SendAsync(request);
    }

    protected static async Task<JsonElement> BodyAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    protected static async Task<JsonElement> DataAsync(HttpResponseMessage response)
        => (await BodyAsync(response)).GetProperty("data");

    protected static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
        => (await BodyAsync(response)).GetProperty("errorCode").GetString();

    private async Task<Guid> TenantLevelIdAsync()
    {
        await using var app = Fixture.CreateAppDbContext();
        return await app.Set<ScopeLevel>().Where(l => l.Key == ScopeLevelKeys.Tenant).Select(l => l.Id).SingleAsync();
    }
}