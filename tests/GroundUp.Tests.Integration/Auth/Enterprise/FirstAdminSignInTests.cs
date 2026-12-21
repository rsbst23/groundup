using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Auth.Services.Enterprise;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Services.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace GroundUp.Tests.Integration.Auth.Enterprise;

/// <summary>
/// GU-69 part 2, Requirement 5 (PR 2) through the API against real Postgres (the realm provisioner is a substitute):
/// the first admin accepts their invitation on the organization's host only, through its realm; registration in the
/// realm closes afterwards, or on the sweep's next run when Keycloak failed; the invitation works once.
/// </summary>
[Collection("AuthEnterprise")]
public sealed class FirstAdminSignInTests : AuthFlowTestBase, IAsyncLifetime
{
    private readonly EnterpriseFlowTestFixture _fixture;

    public FirstAdminSignInTests(EnterpriseFlowTestFixture fixture) : base(fixture)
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
    public async Task Accept_OnTheOrganizationsHost_OpensTheRealmsRegistration()
    {
        var org = await CreateOrganizationAsync();
        // As Keycloak answers: the shared realm's admin client may not read an enterprise realm (found walking
        // TESTING.md Part 16, GU-69 part 3), so the page must not depend on an account look-up there
        Fixture.MockIdentityProviderAdminService.FindUserByEmailAsync(org.Realm, Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<IdentityProviderUserDto?>.Fail("Forbidden", 403));

        var response = await StartAsync(org, org.Host);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var redirectUrl = await RedirectUrlAsync(response);
        redirectUrl.Should().Contain("prompt=create", "Keycloak 26.3 reads prompt=create only from the address itself");
        var pushed = Fixture.PushedRequests.For(redirectUrl);
        pushed["prompt"].Should().Be("create", "the first admin registers a password account in the realm");
        pushed["login_hint"].Should().Be(org.Email);
        await using var context = Fixture.CreateAuthDbContext();
        (await context.AuthFlowStates.AsNoTracking().SingleAsync(s => s.InvitationId == org.InvitationId)).Realm.Should().Be(org.Realm);
    }

    [Fact]
    public async Task Accept_OnTheSharedHost_Forbidden()
    {
        var org = await CreateOrganizationAsync();

        var response = await StartAsync(org, host: null);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.InvitationWrongOrganization);
    }

    [Fact]
    public async Task Callback_OnTheHost_MakesTheFirstAdminAMemberOfTheRealm_AndClosesRegistration()
    {
        var org = await CreateOrganizationAsync();
        var sub = $"kc-first-{Guid.NewGuid():N}";

        var response = await CallbackAsync(org, sub, org.Realm);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        ExtractCookieValue(response, "OrgAuthToken").Should().NotBeNullOrEmpty();
        await using var context = Fixture.CreateAuthDbContext();
        var user = await context.Users.AsNoTracking().SingleAsync(u => u.ExternalUserId == sub);
        user.RealmName.Should().Be(org.Realm);
        (await context.Memberships.AsNoTracking().SingleAsync(m => m.UserId == user.Id && m.ScopeId == org.TenantId))
            .Status.Should().Be(MembershipStatus.Active);
        (await context.Tenants.AsNoTracking().SingleAsync(t => t.Id == org.TenantId)).RegistrationClosedAt.Should().NotBeNull();
        await _fixture.MockProvisioner.Received(1).SetRegistrationAllowedAsync(org.Realm, false, Arg.Any<CancellationToken>());
        // The first admin may now connect the company's identity provider in the realm's console (design §8)
        await _fixture.MockProvisioner.Received(1).SetIdentityProviderAdminAsync(org.Realm, sub, true, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task RealmStatus_ShowsRegistrationOpenThenClosed_AndTheConsoleAddress_ForSystemAdminsOnly()
    {
        var org = await CreateOrganizationAsync();

        var before = await RealmStatusAsync(org, org.SystemAdminToken);
        (await CallbackAsync(org, $"kc-first-{Guid.NewGuid():N}", org.Realm)).StatusCode.Should().Be(HttpStatusCode.OK);
        var after = await RealmStatusAsync(org, org.SystemAdminToken);
        var member = await Client.SendAsync(CreateBearerRequest(HttpMethod.Get,
            $"/api/organizations/enterprise/{org.TenantId}/realm-status", Fixture.GenerateTestToken(Guid.NewGuid())));

        before.GetProperty("registrationClosedAt").ValueKind.Should().Be(JsonValueKind.Null);
        before.GetProperty("consoleUrl").GetString().Should().Be($"https://keycloak.test/admin/{org.Realm}/console/");
        after.GetProperty("registrationClosedAt").ValueKind.Should().Be(JsonValueKind.String);
        member.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task TenantAdmins_AreTheRealmsUsersWithTheBuiltInAdminRoleAndAnActiveMembership()
    {
        var org = await CreateOrganizationAsync();
        var sub = $"kc-first-{Guid.NewGuid():N}";
        using var scope = Fixture.Services.CreateScope();
        var repository = scope.ServiceProvider.GetRequiredService<GroundUp.Auth.Data.Abstractions.IEnterpriseOrganizationRepository>();

        (await repository.ListTenantAdminIdentitiesAsync(org.TenantId, org.Realm)).Should().BeEmpty("the first admin has not signed in yet");
        (await CallbackAsync(org, sub, org.Realm)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await repository.ListTenantAdminIdentitiesAsync(org.TenantId, org.Realm)).Should().BeEquivalentTo([sub]);
        (await repository.ListTenantAdminIdentitiesAsync(org.TenantId, "org-another-realm")).Should().BeEmpty();
    }

    [Fact]
    public async Task Callback_KeycloakFailsToCloseRegistration_TheAcceptanceStands_AndTheSweepClosesItLater()
    {
        var org = await CreateOrganizationAsync();
        _fixture.MockProvisioner.SetRegistrationAllowedAsync(org.Realm, false, Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("down", 502, "IDP_ERROR"), OperationResult.Ok());

        var response = await CallbackAsync(org, $"kc-first-{Guid.NewGuid():N}", org.Realm);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await RegistrationClosedAtAsync(org)).Should().BeNull();

        using (var scope = Fixture.Services.CreateScope())
        {
            await scope.ServiceProvider.GetRequiredService<EnterpriseRealmMaintenance>().CloseAllRegistrationAsync(CancellationToken.None);
        }

        (await RegistrationClosedAtAsync(org)).Should().NotBeNull();
        await _fixture.MockProvisioner.Received(2).SetRegistrationAllowedAsync(org.Realm, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SignIn_OnTheHostWithTheInvitedVerifiedEmail_AcceptsThePendingInvitationWithoutTheLink()
    {
        // GU-69 part 2, Requirement 4.4: the verified email claims the invitation's pending user; Pre-registered only
        var org = await CreateOrganizationAsync();
        await using (var context = Fixture.CreateAuthDbContext())
        {
            await context.Tenants.Where(t => t.Id == org.TenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(t => t.JoinPolicy, JoinPolicy.PreRegisteredOnly));
        }

        var sub = $"kc-first-{Guid.NewGuid():N}";
        var state = await CreatePendingFlowStateAsync(FlowType.Login, tenantId: org.TenantId, realm: org.Realm);
        SetupSuccessfulCodeExchange(sub, state.Nonce, org.Email);
        Fixture.MockIdentityProviderService.GetUserInfoAsync(Arg.Any<string>(), Arg.Any<string?>())
            .Returns(new GroundUp.Auth.Core.Dtos.ExternalUserInfo(sub, org.Email, "First Admin",
                new Dictionary<string, string> { ["email_verified"] = "true" }));
        var request = CreateCallbackRequest("auth-code-login", state.StateToken);
        request.Headers.Host = org.Host;

        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        await using var check = Fixture.CreateAuthDbContext();
        (await check.Invitations.AsNoTracking().SingleAsync(i => i.Id == org.InvitationId)).Status.Should().Be(InvitationStatus.Accepted);
        var user = await check.Users.AsNoTracking().SingleAsync(u => u.ExternalUserId == sub);
        (await check.Memberships.AsNoTracking().SingleAsync(m => m.UserId == user.Id && m.ScopeId == org.TenantId))
            .Status.Should().Be(MembershipStatus.Active);
        await _fixture.MockProvisioner.Received(1).SetRegistrationAllowedAsync(org.Realm, false, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Callback_ThroughTheSharedRealm_Refused()
    {
        var org = await CreateOrganizationAsync();

        var response = await CallbackAsync(org, $"kc-first-{Guid.NewGuid():N}", realm: null);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.WrongRealm);
        await _fixture.MockProvisioner.DidNotReceiveWithAnyArgs().SetRegistrationAllowedAsync(default!, default, default);
    }

    [Fact]
    public async Task AfterAcceptance_TheLinkIsUsed_AndNoNewFirstAdminInvitation()
    {
        var org = await CreateOrganizationAsync();
        (await CallbackAsync(org, $"kc-first-{Guid.NewGuid():N}", org.Realm)).StatusCode.Should().Be(HttpStatusCode.OK);

        var again = await StartAsync(org, org.Host);
        var request = CreateBearerRequest(HttpMethod.Post, $"/api/organizations/enterprise/{org.TenantId}/first-admin-invitation", org.SystemAdminToken);
        request.Content = JsonContent.Create(new { email = $"other-{Guid.NewGuid():N}@acme.example" });
        var newInvitation = await Client.SendAsync(request);

        again.StatusCode.Should().Be(HttpStatusCode.Gone);
        (await ErrorCodeAsync(again)).Should().Be(AuthErrorCodes.InvitationAlreadyUsed);
        newInvitation.StatusCode.Should().Be(HttpStatusCode.Conflict, await newInvitation.Content.ReadAsStringAsync());
    }

    // ── Helpers ───────────────────────────────────────────────────

    private sealed record Org(Guid TenantId, string Realm, string Host, Guid InvitationId, string Email, string Token, string SystemAdminToken);

    private async Task<Org> CreateOrganizationAsync()
    {
        var adminToken = await SystemAdminTokenAsync();
        var slug = $"ent-{Guid.NewGuid():N}"[..16];
        var email = $"admin-{slug}@acme.example";
        var request = CreateBearerRequest(HttpMethod.Post, "/api/organizations/enterprise", adminToken);
        request.Content = JsonContent.Create(new CreateEnterpriseOrganizationDto("Acme", slug, email));
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());

        await using var context = Fixture.CreateAuthDbContext();
        var tenant = await context.Tenants.AsNoTracking().SingleAsync(t => t.Slug == slug);
        var invitation = await context.Invitations.AsNoTracking().SingleAsync(i => i.TenantId == tenant.Id);
        return new Org(tenant.Id, tenant.RealmName!, $"{slug}.{AuthFlowTestFixture.TestDefaultDomain}", invitation.Id, email,
            Fixture.InvitationEmails.TokenFor(invitation.Id), adminToken);
    }

    private async Task<HttpResponseMessage> StartAsync(Org org, string? host)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/auth/invitations/accept") { Content = JsonContent.Create(new { token = org.Token }) };
        if (host is not null)
        {
            request.Headers.Host = host;
        }

        return await Client.SendAsync(request);
    }

    private async Task<HttpResponseMessage> CallbackAsync(Org org, string sub, string? realm)
    {
        var state = await CreatePendingFlowStateAsync(FlowType.Invitation, invitationId: org.InvitationId, tenantId: org.TenantId, realm: realm);
        SetupFullSuccessfulCallback(sub, state.Nonce, org.Email);
        var request = CreateCallbackRequest("auth-code-first-admin", state.StateToken);
        request.Headers.Host = org.Host;
        return await Client.SendAsync(request);
    }

    private async Task<JsonElement> RealmStatusAsync(Org org, string token)
    {
        var response = await Client.SendAsync(CreateBearerRequest(HttpMethod.Get, $"/api/organizations/enterprise/{org.TenantId}/realm-status", token));
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("data");
    }

    private async Task<DateTime?> RegistrationClosedAtAsync(Org org)
    {
        await using var context = Fixture.CreateAuthDbContext();
        return await context.Tenants.AsNoTracking().Where(t => t.Id == org.TenantId).Select(t => t.RegistrationClosedAt).SingleAsync();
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

    private static async Task<string> RedirectUrlAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("redirectUrl").GetString()!;

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.TryGetProperty("errorCode", out var code)
            ? code.GetString()
            : null;
}
