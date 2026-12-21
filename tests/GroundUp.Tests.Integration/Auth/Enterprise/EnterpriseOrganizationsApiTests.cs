using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Postgres.Seeders;
using GroundUp.Auth.Services;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Services.Settings;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth.Enterprise;

/// <summary>
/// GU-69 Requirements 3, 6, 7 and 8 through the API against real Postgres (the realm provisioner is a substitute):
/// the status codes and bodies, self-service on and off, both limits, two requests for one slug at once, a failure
/// that leaves nothing behind, organizations being created hidden from hosts and addresses, and the first-admin
/// invitation on the organization's host.
/// </summary>
[Collection("AuthEnterprise")]
public sealed class EnterpriseOrganizationsApiTests : AuthFlowTestBase, IAsyncLifetime
{
    private readonly EnterpriseFlowTestFixture _fixture;
    private readonly List<Guid> _writtenValueIds = [];
    private Guid _systemLevelId;

    public EnterpriseOrganizationsApiTests(EnterpriseFlowTestFixture fixture) : base(fixture)
    {
        _fixture = fixture;
    }

    public async Task InitializeAsync()
    {
        _fixture.ResetProvisioner();
        using var scope = Fixture.Services.CreateScope();
        var settings = Unrestricted(scope.ServiceProvider);
        await new DefaultAuthSettingsSeeder(settings, NullLogger<DefaultAuthSettingsSeeder>.Instance).SeedAsync();
        _systemLevelId = await scope.ServiceProvider.GetRequiredService<GroundUpDbContext>().Set<ScopeLevel>()
            .Where(l => l.Key == ScopeLevelKeys.System).Select(l => l.Id).SingleAsync();
    }

    public async Task DisposeAsync()
    {
        using var scope = Fixture.Services.CreateScope();
        var settings = Unrestricted(scope.ServiceProvider);
        foreach (var id in Enumerable.Reverse(_writtenValueIds))
        {
            await settings.DeleteValueAsync(id);
        }

        _fixture.ResetProvisioner();
    }

    // ── Creating one ──────────────────────────────────────────────

    [Fact]
    public async Task Create_SystemAdmin_201_WithTheOrganization_AndItsFirstAdminInvitedOnItsHost()
    {
        var token = await SystemAdminTokenAsync();
        var slug = NewSlug();

        var response = await CreateAsync(token, slug, $"admin-{slug}@acme.example");

        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadAsStringAsync();
        var data = JsonDocument.Parse(body).RootElement.GetProperty("data");
        data.GetProperty("slug").GetString().Should().Be(slug);
        data.GetProperty("address").GetString().Should().Be($"https://{slug}.{AuthFlowTestFixture.TestDefaultDomain}");
        data.GetProperty("firstAdminInvitationSent").GetBoolean().Should().BeTrue();
        body.Should().NotContain(EnterpriseRealmNames.Prefix, "the realm name is not part of the response");

        await using var context = Fixture.CreateAuthDbContext();
        var tenant = await context.Tenants.AsNoTracking().SingleAsync(t => t.Slug == slug);
        tenant.TenantType.Should().Be(TenantType.Enterprise);
        tenant.IsActive.Should().BeTrue();
        tenant.ProvisioningStartedAt.Should().BeNull();
        var invitation = await context.Invitations.AsNoTracking().SingleAsync(i => i.TenantId == tenant.Id);
        invitation.Kind.Should().Be(InvitationKind.FirstAdmin);
        (await context.Users.AsNoTracking().SingleAsync(u => u.Id == invitation.UserId)).RealmName.Should().Be(tenant.RealmName);
        Fixture.InvitationEmails.LatestFor(invitation.Id).AcceptUrl
            .Should().StartWith($"https://{slug}.{AuthFlowTestFixture.TestDefaultDomain}/invite/");
        // The creator gets the same link to pass on (GU-69 part 3)
        data.GetProperty("firstAdminAcceptUrl").GetString().Should().Be(Fixture.InvitationEmails.LatestFor(invitation.Id).AcceptUrl);
        await _fixture.MockProvisioner.Received(1).CreateRealmAsync(
            Arg.Is<EnterpriseRealmSpec>(s => s.RealmName == tenant.RealmName), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_NotSignedIn_401()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/organizations/enterprise")
        {
            Content = JsonContent.Create(new CreateEnterpriseOrganizationDto("Acme", NewSlug(), "a@acme.example"))
        };

        (await Client.SendAsync(request)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_NotASystemAdmin_SelfServiceOff_403SystemAdminRequired()
    {
        var (token, _) = await PlainUserAsync();

        var response = await CreateAsync(token, NewSlug(), "a@acme.example");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.SystemAdminRequired);
    }

    [Fact]
    public async Task Create_SelfService_VerifiedEmail_Once_ThenTheirLimit()
    {
        await SetAsync(EnterpriseSettingKeys.Creation, EnterpriseSettingKeys.CreationVerifiedUsers);
        var (token, _) = await PlainUserAsync(emailVerified: true);

        (await CreateAsync(token, NewSlug(), "me@acme.example")).StatusCode.Should().Be(HttpStatusCode.Created);
        var second = await CreateAsync(token, NewSlug(), "me@acme.example");

        second.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await ErrorCodeAsync(second)).Should().Be(AuthErrorCodes.EnterpriseLimitReached);
    }

    [Fact]
    public async Task Create_SelfService_UnverifiedEmail_403()
    {
        await SetAsync(EnterpriseSettingKeys.Creation, EnterpriseSettingKeys.CreationVerifiedUsers);
        var (token, _) = await PlainUserAsync(emailVerified: false);

        var response = await CreateAsync(token, NewSlug(), "me@acme.example");

        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.EmailNotVerified);
    }

    [Fact]
    public async Task Create_DeploymentLimitReached_422_AndNothingWritten()
    {
        await using (var context = Fixture.CreateAuthDbContext())
        {
            var existing = await context.Tenants.CountAsync(t => t.TenantType == TenantType.Enterprise);
            await SetAsync(EnterpriseSettingKeys.MaxOrganizations, existing.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        var slug = NewSlug();
        var response = await CreateAsync(await SystemAdminTokenAsync(), slug, "a@acme.example");

        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.EnterpriseLimitReached);
        await using var verify = Fixture.CreateAuthDbContext();
        (await verify.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Slug == slug)).Should().BeFalse();
    }

    [Fact]
    public async Task Create_InvalidRequest_400WithFieldErrors()
    {
        var response = await CreateAsync(await SystemAdminTokenAsync(), "Not A Slug", "not-an-email");

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var fields = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("fieldErrors")
            .EnumerateArray().Select(e => e.GetProperty("field").GetString()).ToList();
        fields.Should().BeEquivalentTo("slug", "firstAdminEmail");
    }

    [Fact]
    public async Task Create_SlugTaken_409()
    {
        var slug = NewSlug();
        await SeedTenantAsync("Taken", slug);

        var response = await CreateAsync(await SystemAdminTokenAsync(), slug, "a@acme.example");

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ErrorCodeAsync(response)).Should().Be("SLUG_COLLISION");
    }

    [Fact]
    public async Task Create_TwoAtOnceWithOneSlug_OneSucceeds_OneRealm()
    {
        var token = await SystemAdminTokenAsync();
        var slug = NewSlug();

        var responses = await Task.WhenAll(CreateAsync(token, slug, "a@acme.example"), CreateAsync(token, slug, "b@acme.example"));

        responses.Select(r => r.StatusCode).Should().BeEquivalentTo([HttpStatusCode.Created, HttpStatusCode.Conflict]);
        await _fixture.MockProvisioner.Received(1).CreateRealmAsync(Arg.Any<EnterpriseRealmSpec>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Create_TheClientStepFails_502_AndNothingIsLeftBehind()
    {
        _fixture.MockProvisioner.CreateAppClientAsync(default!, default!, default)
            .ReturnsForAnyArgs(OperationResult.Fail("refused", 502, AuthErrorCodes.IdpError));
        var slug = NewSlug();

        var response = await CreateAsync(await SystemAdminTokenAsync(), slug, $"first-{slug}@acme.example");

        response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.IdpError);
        await _fixture.MockProvisioner.ReceivedWithAnyArgs(1).DeleteRealmAsync(default!, default);
        await using var context = Fixture.CreateAuthDbContext();
        (await context.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Slug == slug)).Should().BeFalse();
        (await context.Users.AnyAsync(u => u.Email == $"first-{slug}@acme.example")).Should().BeFalse();
    }

    [Fact]
    public async Task AnOrganizationBeingCreated_IsNotResolvedByItsHostOrAddress()
    {
        var slug = NewSlug();
        await using (var context = Fixture.CreateAuthDbContext())
        {
            var repository = new GroundUp.Auth.Repositories.EnterpriseOrganizationRepository(context, new PostgresUniqueConstraintDetector());
            (await repository.AddProvisioningAsync("Being made", slug, DateTime.UtcNow)).Success.Should().BeTrue();
        }

        using var scope = Fixture.Services.CreateScope();
        var resolver = scope.ServiceProvider.GetRequiredService<IHostTenantResolver>();
        (await resolver.ResolveAsync(new HostString($"{slug}.{AuthFlowTestFixture.TestDefaultDomain}"))).Should().BeNull();
        var hierarchy = scope.ServiceProvider.GetServices<IScopeHierarchy>().OfType<GroundUp.Auth.Data.Postgres.Scopes.TenantScopeHierarchy>().Single();
        (await hierarchy.FindByKeyAsync(ScopeLevelKeys.System, ScopeIds.System, slug)).Should().BeNull();
    }

    [Fact]
    public async Task CreationOptions_SystemAdmin_Allowed_WithTheAddressPattern()
    {
        var response = await Client.SendAsync(CreateBearerRequest(HttpMethod.Get, "/api/organizations/enterprise/creation", await SystemAdminTokenAsync()));

        var data = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("data");
        data.GetProperty("allowed").GetBoolean().Should().BeTrue();
        data.GetProperty("addressPattern").GetString().Should().Be($"https://{{slug}}.{AuthFlowTestFixture.TestDefaultDomain}");
    }

    // ── The first-admin invitation ────────────────────────────────

    [Fact]
    public async Task FirstAdminInvitation_ResendRevokeAndInviteAgain()
    {
        var token = await SystemAdminTokenAsync();
        var slug = NewSlug();
        (await CreateAsync(token, slug, $"first-{slug}@acme.example")).StatusCode.Should().Be(HttpStatusCode.Created);
        var tenantId = (await GetTenantBySlugAsync(slug))!.Id;
        var path = $"/api/organizations/enterprise/{tenantId}/first-admin-invitation";

        var resent = await Client.SendAsync(CreateBearerRequest(HttpMethod.Post, $"{path}/resend", token));
        resent.StatusCode.Should().Be(HttpStatusCode.OK);
        var resentData = JsonDocument.Parse(await resent.Content.ReadAsStringAsync()).RootElement.GetProperty("data");
        resentData.GetProperty("acceptUrl").GetString().Should()
            .Be(Fixture.InvitationEmails.LatestFor(resentData.GetProperty("invitation").GetProperty("id").GetGuid()).AcceptUrl);
        (await Client.SendAsync(CreateBearerRequest(HttpMethod.Post, $"{path}/revoke", token))).StatusCode.Should().Be(HttpStatusCode.OK);
        var again = CreateBearerRequest(HttpMethod.Post, path, token);
        again.Content = JsonContent.Create(new FirstAdminInvitationRequestDto($"next-{slug}@acme.example"));
        var invited = await Client.SendAsync(again);

        invited.StatusCode.Should().Be(HttpStatusCode.Created);
        JsonDocument.Parse(await invited.Content.ReadAsStringAsync()).RootElement.GetProperty("data").GetProperty("acceptUrl").GetString()
            .Should().StartWith($"https://{slug}.{AuthFlowTestFixture.TestDefaultDomain}/invite/");
        var latest = await Client.SendAsync(CreateBearerRequest(HttpMethod.Get, path, token));
        var latestBody = await latest.Content.ReadAsStringAsync();
        JsonDocument.Parse(latestBody).RootElement.GetProperty("data").GetProperty("email").GetString()
            .Should().Be($"next-{slug}@acme.example");
        latestBody.Should().NotContain("acceptUrl", "a read never carries the link");
    }

    [Fact]
    public async Task FirstAdminInvitation_NotASystemAdmin_403()
    {
        var (token, _) = await PlainUserAsync();

        var response = await Client.SendAsync(CreateBearerRequest(HttpMethod.Post,
            $"/api/organizations/enterprise/{Guid.NewGuid()}/first-admin-invitation/resend", token));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task FirstAdminInvitation_TheSelfServiceCreator_ListsAndResendsIt_UntilAFirstAdminJoins()
    {
        await SetAsync(EnterpriseSettingKeys.Creation, EnterpriseSettingKeys.CreationVerifiedUsers);
        var (creator, _) = await PlainUserAsync(emailVerified: true);
        var (someoneElse, _) = await PlainUserAsync(emailVerified: true);
        var slug = NewSlug();
        (await CreateAsync(creator, slug, $"first-{slug}@acme.example")).StatusCode.Should().Be(HttpStatusCode.Created);
        var tenantId = (await GetTenantBySlugAsync(slug))!.Id;
        var path = $"/api/organizations/enterprise/{tenantId}/first-admin-invitation";

        // The creator's organizations, with the pending first-admin invitation and no link
        var mine = await Client.SendAsync(CreateBearerRequest(HttpMethod.Get, "/api/organizations/enterprise/created-by-me", creator));
        mine.StatusCode.Should().Be(HttpStatusCode.OK);
        var mineBody = await mine.Content.ReadAsStringAsync();
        var listed = JsonDocument.Parse(mineBody).RootElement.GetProperty("data").EnumerateArray().Should().ContainSingle().Subject;
        listed.GetProperty("id").GetGuid().Should().Be(tenantId);
        listed.GetProperty("address").GetString().Should().Be($"https://{slug}.{AuthFlowTestFixture.TestDefaultDomain}");
        listed.GetProperty("firstAdminInvitation").GetProperty("email").GetString().Should().Be($"first-{slug}@acme.example");
        mineBody.Should().NotContain("acceptUrl");

        // The creator resends it and gets the new link; someone else may not, and has no organizations
        var resent = await Client.SendAsync(CreateBearerRequest(HttpMethod.Post, $"{path}/resend", creator));
        resent.StatusCode.Should().Be(HttpStatusCode.OK);
        JsonDocument.Parse(await resent.Content.ReadAsStringAsync()).RootElement.GetProperty("data").GetProperty("acceptUrl").GetString()
            .Should().StartWith($"https://{slug}.{AuthFlowTestFixture.TestDefaultDomain}/invite/");
        (await Client.SendAsync(CreateBearerRequest(HttpMethod.Post, $"{path}/resend", someoneElse))).StatusCode
            .Should().Be(HttpStatusCode.Forbidden);
        var theirs = await Client.SendAsync(CreateBearerRequest(HttpMethod.Get, "/api/organizations/enterprise/created-by-me", someoneElse));
        JsonDocument.Parse(await theirs.Content.ReadAsStringAsync()).RootElement.GetProperty("data").GetArrayLength().Should().Be(0);

        // Once a first admin has joined, the organization's own admins take over
        await using (var context = Fixture.CreateAuthDbContext())
        {
            await context.Invitations.Where(i => i.TenantId == tenantId)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.Status, InvitationStatus.Accepted));
        }

        (await Client.SendAsync(CreateBearerRequest(HttpMethod.Get, path, creator))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    // ── Helpers ───────────────────────────────────────────────────

    private static string NewSlug() => $"ent-{Guid.NewGuid():N}"[..16];

    private Task<HttpResponseMessage> CreateAsync(string token, string slug, string email)
    {
        var request = CreateBearerRequest(HttpMethod.Post, "/api/organizations/enterprise", token);
        request.Content = JsonContent.Create(new CreateEnterpriseOrganizationDto("Acme", slug, email));
        return Client.SendAsync(request);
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

    /// <summary>A signed-in shared-realm user who is not a System Admin; Keycloak reports their email as verified or not.</summary>
    private async Task<(string Token, Guid UserId)> PlainUserAsync(bool emailVerified = false)
    {
        var sub = $"kc-user-{Guid.NewGuid():N}";
        var email = $"user-{Guid.NewGuid():N}@example.com";
        var userId = await SeedUserAsync(sub, email);
        Fixture.MockIdentityProviderAdminService
            .FindUserByEmailAsync(AuthFlowTestFixture.TestKeycloakRealm, email, Arg.Any<CancellationToken>())
            .Returns(OperationResult<IdentityProviderUserDto?>.Ok(new IdentityProviderUserDto(sub, email, emailVerified)));
        return (Fixture.GenerateTestToken(userId, email: email), userId);
    }

    private async Task SetAsync(string key, string value)
    {
        using var scope = Fixture.Services.CreateScope();
        var result = await Unrestricted(scope.ServiceProvider).SetAsync(key, value, _systemLevelId, null);
        result.Success.Should().BeTrue(result.Message);
        _writtenValueIds.Add(result.Data!.Id);
    }

    private static ISettingsService Unrestricted(IServiceProvider provider)
        => ActivatorUtilities.CreateInstance<SettingsService>(provider, new AllowAllSettingsAuthorizer());

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.TryGetProperty("errorCode", out var code)
            ? code.GetString()
            : null;
}
