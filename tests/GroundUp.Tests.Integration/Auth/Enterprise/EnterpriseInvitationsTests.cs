using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Core.Scopes;
using GroundUp.Services.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.Enterprise;

/// <summary>
/// GU-69 part 2, Requirement 6 (PR 4) through the API against real Postgres: an enterprise organization's Tenant Admin
/// invites people; each invitee is a user of its realm (never the shared realm's user with the same email), the link is
/// on its host and only works there, several emails go at once, and signing in on the host with the invited verified
/// email accepts the invitation under either join policy.
/// </summary>
[Collection("AuthEnterprise")]
public sealed class EnterpriseInvitationsTests : AuthFlowTestBase, IAsyncLifetime
{
    private readonly EnterpriseFlowTestFixture _fixture;

    public EnterpriseInvitationsTests(EnterpriseFlowTestFixture fixture) : base(fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        _fixture.ResetProvisioner();
        using var scope = Fixture.Services.CreateScope();
        var settings = ActivatorUtilities.CreateInstance<SettingsService>(scope.ServiceProvider, new AllowAllSettingsAuthorizer());
        await new DefaultAuthSettingsSeeder(settings, NullLogger<DefaultAuthSettingsSeeder>.Instance).SeedAsync();
    }

    public Task DisposeAsync()
    {
        _fixture.ResetProvisioner();
        return Task.CompletedTask;
    }

    [Fact]
    public async Task Invite_MakesAPendingUserOfTheRealm_WithTheLinkOnTheHost_NotTheSharedUserWithThatEmail()
    {
        var org = await CreateOrganizationWithAdminAsync();
        var email = $"ana-{Guid.NewGuid():N}@acme.example";
        var sharedUser = await SeedUserAsync($"kc-shared-{Guid.NewGuid():N}", email);

        var sent = await InviteAsync(org, email);
        var invitation = sent.Invitation;

        invitation.UserId.Should().NotBe(sharedUser);
        sent.AcceptUrl.Should().StartWith($"https://{org.Host}/invite/", "the sender gets the link on the host (GU-69 part 3)");
        await using var context = Fixture.CreateAuthDbContext();
        (await context.Users.AsNoTracking().SingleAsync(u => u.Id == invitation.UserId)).RealmName.Should().Be(org.Realm);
        Fixture.InvitationEmails.LatestFor(invitation.Id).AcceptUrl.Should().StartWith($"https://{org.Host}/invite/");
    }

    [Fact]
    public async Task Lookup_GivesTheOrganizationsAddress_AndAcceptWorksOnItsHostOnly()
    {
        var org = await CreateOrganizationWithAdminAsync();
        var invitation = (await InviteAsync(org, $"ben-{Guid.NewGuid():N}@acme.example")).Invitation;
        var token = Fixture.InvitationEmails.TokenFor(invitation.Id);

        var lookup = await Client.SendAsync(Json(HttpMethod.Post, "/auth/invitations/lookup", new { token }, host: null));
        var onShared = await Client.SendAsync(Json(HttpMethod.Post, "/auth/invitations/accept", new { token }, host: null));
        var onHost = await Client.SendAsync(Json(HttpMethod.Post, "/auth/invitations/accept", new { token }, org.Host));

        (await DataOrRootAsync(lookup)).GetProperty("organizationOrigin").GetString().Should().Be($"https://{org.Host}");
        onShared.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        onHost.StatusCode.Should().Be(HttpStatusCode.OK, await onHost.Content.ReadAsStringAsync());
        var pushed = Fixture.PushedRequests.For((await DataOrRootAsync(onHost)).GetProperty("redirectUrl").GetString()!);
        pushed.Should().NotContainKey("prompt", "registration is closed: the account comes from the company's sign-in");
    }

    [Theory]
    [InlineData(JoinPolicy.Open)]
    [InlineData(JoinPolicy.PreRegisteredOnly)]
    public async Task SignIn_WithTheInvitedVerifiedEmail_AcceptsTheInvitationWithItsRole(JoinPolicy policy)
    {
        var org = await CreateOrganizationWithAdminAsync(policy);
        var email = $"cy-{Guid.NewGuid():N}@acme.example";
        var invitation = (await InviteAsync(org, email)).Invitation;
        var sub = $"kc-cy-{Guid.NewGuid():N}";

        var response = await SignInAsync(org, sub, email);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        await using var context = Fixture.CreateAuthDbContext();
        (await context.Invitations.AsNoTracking().SingleAsync(i => i.Id == invitation.Id)).Status.Should().Be(InvitationStatus.Accepted);
        var user = await context.Users.AsNoTracking().SingleAsync(u => u.ExternalUserId == sub);
        user.Id.Should().Be(invitation.UserId, "the verified email claimed the invitation's pending user");
        (await context.UserRoles.AsNoTracking().AnyAsync(r => r.UserId == user.Id && r.RoleId == org.EditorRoleId && r.ScopeId == org.TenantId))
            .Should().BeTrue();
    }

    [Fact]
    public async Task SignIn_Open_AfterTheInvitationExpired_JoinsWithoutTheInvitationsRole()
    {
        var org = await CreateOrganizationWithAdminAsync(JoinPolicy.Open);
        var email = $"fay-{Guid.NewGuid():N}@acme.example";
        var invitation = (await InviteAsync(org, email)).Invitation;
        await using (var expire = Fixture.CreateAuthDbContext())
        {
            await expire.Invitations.Where(i => i.Id == invitation.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.ExpiresAt, DateTime.UtcNow.AddHours(-1)));
        }

        var sub = $"kc-fay-{Guid.NewGuid():N}";
        var response = await SignInAsync(org, sub, email);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        await using var context = Fixture.CreateAuthDbContext();
        var user = await context.Users.AsNoTracking().SingleAsync(u => u.ExternalUserId == sub);
        (await context.Memberships.AsNoTracking().SingleAsync(m => m.UserId == user.Id && m.ScopeId == org.TenantId))
            .Status.Should().Be(MembershipStatus.Active);
        (await context.UserRoles.AsNoTracking().AnyAsync(r => r.UserId == user.Id && r.RoleId == org.EditorRoleId))
            .Should().BeFalse("an expired invitation's role is not kept; Open gives the default role only");
    }

    [Fact]
    public async Task Bulk_InvitesEachEmail_WithAResultEach()
    {
        var org = await CreateOrganizationWithAdminAsync();
        var first = $"dee-{Guid.NewGuid():N}@acme.example";
        var second = $"eve-{Guid.NewGuid():N}@acme.example";
        await InviteAsync(org, second);

        var request = OnHost(CreateBearerRequest(HttpMethod.Post, "/api/invitations/bulk", org.AdminToken), org.Host);
        request.Content = JsonContent.Create(new { emails = new[] { first, second, "nope" }, roleId = org.EditorRoleId });
        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var results = (await DataOrRootAsync(response)).EnumerateArray()
            .Select(r => (r.GetProperty("email").GetString(), r.GetProperty("outcome").GetString())).ToList();
        results.Should().Equal((first, "created"), (second, "alreadyInvited"), ("nope", "invalid"));
    }

    // ── Helpers ───────────────────────────────────────────────────

    private sealed record Org(Guid TenantId, string Realm, string Host, string AdminToken, Guid EditorRoleId);

    /// <summary>An enterprise organization whose first admin has joined (so registration is closed), and an Editor role.</summary>
    private async Task<Org> CreateOrganizationWithAdminAsync(JoinPolicy policy = JoinPolicy.Open)
    {
        var systemAdmin = await SystemAdminTokenAsync();
        var slug = $"ent-{Guid.NewGuid():N}"[..16];
        var adminEmail = $"admin-{slug}@acme.example";
        var create = CreateBearerRequest(HttpMethod.Post, "/api/organizations/enterprise", systemAdmin);
        create.Content = JsonContent.Create(new CreateEnterpriseOrganizationDto("Acme", slug, adminEmail));
        (await Client.SendAsync(create)).StatusCode.Should().Be(HttpStatusCode.Created);

        await using var context = Fixture.CreateAuthDbContext();
        var tenant = await context.Tenants.AsNoTracking().SingleAsync(t => t.Slug == slug);
        var firstAdmin = await context.Invitations.AsNoTracking().SingleAsync(i => i.TenantId == tenant.Id);
        var host = $"{slug}.{AuthFlowTestFixture.TestDefaultDomain}";

        var state = await CreatePendingFlowStateAsync(FlowType.Invitation, invitationId: firstAdmin.Id, tenantId: tenant.Id, realm: tenant.RealmName);
        SetupFullSuccessfulCallback($"kc-admin-{Guid.NewGuid():N}", state.Nonce, adminEmail);
        var callback = CreateCallbackRequest("auth-code-first-admin", state.StateToken);
        callback.Headers.Host = host;
        (await Client.SendAsync(callback)).StatusCode.Should().Be(HttpStatusCode.OK);

        await context.Tenants.Where(t => t.Id == tenant.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.JoinPolicy, policy));
        var editorRoleId = await SeedRoleAsync(tenant.Id, "Editor");
        return new Org(tenant.Id, tenant.RealmName!, host, Fixture.GenerateTestToken(firstAdmin.UserId, tenant.Id), editorRoleId);
    }

    private async Task<SentInvitationDto> InviteAsync(Org org, string email)
    {
        var request = OnHost(CreateBearerRequest(HttpMethod.Post, "/api/invitations", org.AdminToken), org.Host);
        request.Content = JsonContent.Create(new { email, roleId = org.EditorRoleId });
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataOrRootAsync(response)).Deserialize<SentInvitationDto>(new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
    }

    /// <summary>A sign-in on the organization's host whose company sign-in verified the email.</summary>
    private async Task<HttpResponseMessage> SignInAsync(Org org, string sub, string email)
    {
        var state = await CreatePendingFlowStateAsync(FlowType.Login, tenantId: org.TenantId, realm: org.Realm);
        SetupSuccessfulCodeExchange(sub, state.Nonce, email);
        Fixture.MockIdentityProviderService.GetUserInfoAsync(Arg.Any<string>(), Arg.Any<string?>())
            .Returns(new ExternalUserInfo(sub, email, "Invitee", new Dictionary<string, string> { ["email_verified"] = "true" }));
        var request = CreateCallbackRequest("auth-code-login", state.StateToken);
        request.Headers.Host = org.Host;
        return await Client.SendAsync(request);
    }

    private async Task<string> SystemAdminTokenAsync()
    {
        var adminId = await SeedUserAsync($"kc-sys-{Guid.NewGuid():N}", $"sys-{Guid.NewGuid():N}@example.com");
        await using var context = Fixture.CreateAuthDbContext();
        var systemAdminRole = await context.Roles.Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.SystemAdmin).Select(r => r.Id).SingleAsync();
        context.Memberships.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Membership(adminId, ScopeIds.System));
        context.UserRoles.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Assignment(adminId, systemAdminRole, ScopeIds.System));
        await context.SaveChangesAsync();
        return Fixture.GenerateTestToken(adminId);
    }

    private static HttpRequestMessage OnHost(HttpRequestMessage request, string host)
    {
        request.Headers.Host = host;
        return request;
    }

    private static HttpRequestMessage Json(HttpMethod method, string url, object body, string? host)
    {
        var request = new HttpRequestMessage(method, url) { Content = JsonContent.Create(body) };
        if (host is not null)
        {
            request.Headers.Host = host;
        }

        return request;
    }

    /// <summary>The body's <c>data</c> when it is an OperationResult, else the body itself.</summary>
    private static async Task<JsonElement> DataOrRootAsync(HttpResponseMessage response)
    {
        var root = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        return root.ValueKind == JsonValueKind.Object && root.TryGetProperty("data", out var data) ? data : root;
    }
}
