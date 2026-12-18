using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Repositories;
using GroundUp.Data.Postgres;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth.Repositories;

/// <summary>
/// GU-69 design §3 and §7 against real Postgres: the Provisioning tenant (its realm name from its new id), activating
/// it, the counts, and removing everything a creation that did not finish wrote (G9).
/// </summary>
[Collection("AuthPostgres")]
public sealed class EnterpriseOrganizationRepositoryTests : AuthIntegrationTestBase
{
    public EnterpriseOrganizationRepositoryTests(AuthPostgresFixture fixture) : base(fixture) { }

    private EnterpriseOrganizationRepository CreateRepository() => new(DbContext, new PostgresUniqueConstraintDetector());

    [Fact]
    public async Task AddProvisioningAsync_IsAnInactiveEnterpriseTenant_WithItsRealmNamedFromItsId()
    {
        var slug = $"ent-{Guid.NewGuid():N}"[..20];

        var result = await CreateRepository().AddProvisioningAsync("Acme", slug, DateTime.UtcNow);

        result.StatusCode.Should().Be(201);
        await using var verify = Fixture.CreateContext();
        var tenant = await verify.Tenants.IgnoreQueryFilters().AsNoTracking().SingleAsync(t => t.Slug == slug);
        tenant.Id.Should().Be(result.Data!.Id);
        tenant.RealmName.Should().Be(EnterpriseRealmNames.For(tenant.Id));
        tenant.TenantType.Should().Be(TenantType.Enterprise);
        tenant.IsActive.Should().BeFalse();
        tenant.ProvisioningStartedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task AddProvisioningAsync_SlugTaken_409()
    {
        var slug = $"taken-{Guid.NewGuid():N}"[..20];
        await SeedTenantAsync("Other", slug);

        var result = await CreateRepository().AddProvisioningAsync("Acme", slug, DateTime.UtcNow);

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be("SLUG_COLLISION");
    }

    [Fact]
    public async Task ActivateAsync_MakesItActive_Once()
    {
        var repository = CreateRepository();
        var tenant = (await repository.AddProvisioningAsync("Acme", $"act-{Guid.NewGuid():N}"[..20], DateTime.UtcNow)).Data!;

        (await repository.ActivateAsync(tenant.Id)).Success.Should().BeTrue();
        (await repository.ActivateAsync(tenant.Id)).StatusCode.Should().Be(409, "it is no longer being created");

        await using var verify = Fixture.CreateContext();
        var saved = await verify.Tenants.AsNoTracking().SingleAsync(t => t.Id == tenant.Id);
        saved.IsActive.Should().BeTrue();
        saved.ProvisioningStartedAt.Should().BeNull();
    }

    [Fact]
    public async Task CountAsync_IncludesProvisioning_AndCountCreatedBy_CountsOnePersons()
    {
        var repository = CreateRepository();
        var before = await repository.CountAsync();
        var creator = Guid.NewGuid().ToString();
        var tenant = (await repository.AddProvisioningAsync("Acme", $"cnt-{Guid.NewGuid():N}"[..20], DateTime.UtcNow)).Data!;
        await DbContext.Tenants.IgnoreQueryFilters().Where(t => t.Id == tenant.Id)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.CreatedBy, creator));
        await SeedTenantAsync("Standard", $"std-{Guid.NewGuid():N}"[..20]);

        (await repository.CountAsync()).Should().Be(before + 1, "Provisioning counts, standard organizations do not");
        (await repository.CountCreatedByAsync(creator)).Should().Be(1);
    }

    [Fact]
    public async Task RemoveProvisioningAsync_RemovesEveryRowTheCreationWrote_AndFreesTheSlug()
    {
        var repository = CreateRepository();
        var slug = $"rm-{Guid.NewGuid():N}"[..20];
        var tenant = (await repository.AddProvisioningAsync("Acme", slug, DateTime.UtcNow)).Data!;
        var (pendingId, sharedUserId) = await SeedFirstAdminAsync(tenant.Id, tenant.RealmName!);

        (await repository.RemoveProvisioningAsync(tenant.Id)).Success.Should().BeTrue();

        await using var verify = Fixture.CreateContext();
        (await verify.Tenants.IgnoreQueryFilters().AnyAsync(t => t.Id == tenant.Id)).Should().BeFalse();
        (await verify.Invitations.IgnoreQueryFilters().AnyAsync(i => i.TenantId == tenant.Id)).Should().BeFalse();
        (await verify.Memberships.AnyAsync(m => m.ScopeId == tenant.Id)).Should().BeFalse();
        (await verify.UserRoles.IgnoreQueryFilters().AnyAsync(ur => ur.ScopeId == tenant.Id)).Should().BeFalse();
        (await verify.Users.AnyAsync(u => u.Id == pendingId)).Should().BeFalse("the realm's pending first admin goes");
        (await verify.Users.AnyAsync(u => u.Id == sharedUserId)).Should().BeTrue("a user of another realm stays");
        (await repository.AddProvisioningAsync("Acme", slug, DateTime.UtcNow)).StatusCode.Should().Be(201, "the slug is free again");
    }

    [Fact]
    public async Task RemoveProvisioningAsync_AnActiveOrganization_IsRefused_AndNothingToRemoveIsDone()
    {
        var repository = CreateRepository();
        var tenant = (await repository.AddProvisioningAsync("Acme", $"keep-{Guid.NewGuid():N}"[..20], DateTime.UtcNow)).Data!;
        await repository.ActivateAsync(tenant.Id);

        (await repository.RemoveProvisioningAsync(tenant.Id)).StatusCode.Should().Be(409);
        (await repository.RemoveProvisioningAsync(Guid.NewGuid())).Success.Should().BeTrue();

        await using var verify = Fixture.CreateContext();
        (await verify.Tenants.AnyAsync(t => t.Id == tenant.Id)).Should().BeTrue();
    }

    [Fact]
    public async Task GetFirstAdminInvitationAsync_TheLatestFirstAdminOne()
    {
        var repository = CreateRepository();
        var tenant = (await repository.AddProvisioningAsync("Acme", $"inv-{Guid.NewGuid():N}"[..20], DateTime.UtcNow)).Data!;
        await SeedFirstAdminAsync(tenant.Id, tenant.RealmName!);

        var result = await repository.GetFirstAdminInvitationAsync(tenant.Id);

        result.Data!.Kind.Should().Be(InvitationKind.FirstAdmin);
        result.Data.Status.Should().Be(InvitationStatus.Pending);
    }

    [Fact]
    public async Task TenantScopeHierarchy_LabelsEnterpriseOrganizations_AndThoseBeingCreated()
    {
        // GU-69 design §10: scope lists show the labels beside the name
        var repository = CreateRepository();
        var provisioning = (await repository.AddProvisioningAsync("Being made", $"tag-p-{Guid.NewGuid():N}"[..20], DateTime.UtcNow)).Data!;
        var active = (await repository.AddProvisioningAsync("Ready", $"tag-a-{Guid.NewGuid():N}"[..20], DateTime.UtcNow)).Data!;
        await repository.ActivateAsync(active.Id);
        var standard = await SeedTenantAsync("Standard", $"tag-s-{Guid.NewGuid():N}"[..20]);
        var hierarchy = new GroundUp.Auth.Data.Postgres.Scopes.TenantScopeHierarchy(Fixture.CreateContext());

        var page = await hierarchy.GetChildrenAsync(
            GroundUp.Core.Scopes.ScopeLevelKeys.System, GroundUp.Core.Scopes.ScopeIds.System,
            new GroundUp.Core.Models.FilterParams { PageNumber = 1, PageSize = 10 }, [provisioning.Id, active.Id, standard]);

        var tags = page.Items.ToDictionary(i => i.ScopeId, i => i.Tags);
        tags[provisioning.Id].Should().Equal(TenantTags.Enterprise, TenantTags.Provisioning);
        tags[active.Id].Should().Equal(TenantTags.Enterprise);
        tags[standard].Should().BeNull();
    }

    /// <summary>What step 7 writes: a pending user of the realm, its pending membership, the Admin role, the invitation; plus a shared-realm user with the same email.</summary>
    private async Task<(Guid PendingId, Guid SharedUserId)> SeedFirstAdminAsync(Guid tenantId, string realmName)
    {
        var email = $"first-{Guid.NewGuid():N}@example.com";
        var sharedUserId = await SeedUserAsync($"kc-{Guid.NewGuid():N}", email);
        var pending = new User { Email = email, DisplayName = email, IsActive = true, RealmName = realmName };
        DbContext.Users.Add(pending);
        await DbContext.SaveChangesAsync();
        await SeedMembershipAsync(pending.Id, tenantId, MembershipStatus.Pending);
        var adminRole = await EnsureBuiltInAdminAsync(system: false);
        DbContext.UserRoles.Add(new UserRole
        {
            UserId = pending.Id, RoleId = adminRole, LevelId = GroundUp.Tests.Integration.Scopes.TestLevels.TenantId, ScopeId = tenantId,
            Source = RoleAssignmentSource.Invitation
        });
        DbContext.Invitations.Add(new Invitation
        {
            TenantId = tenantId, Email = email, NormalizedEmail = email, RoleId = adminRole, UserId = pending.Id,
            CreatedByUserId = Guid.NewGuid(), TokenHash = Guid.NewGuid().ToString("N"), ExpiresAt = DateTime.UtcNow.AddDays(1),
            Kind = InvitationKind.FirstAdmin
        });
        await DbContext.SaveChangesAsync();
        return (pending.Id, sharedUserId);
    }
}
