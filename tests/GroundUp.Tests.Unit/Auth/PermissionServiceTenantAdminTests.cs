using GroundUp.Auth.Services;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using Microsoft.Extensions.Caching.Memory;
using NSubstitute;
using static GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit;

namespace GroundUp.Tests.Unit.Auth;

/// <summary>
/// The TenantAdmin rule in <see cref="PermissionService"/> (Requirements 10.4–10.7; GU-103 D5):
/// a TenantAdmin of the current tenant holds every key, including keys denied in that tenant; the
/// rule does not reach other tenants. TenantAdmin is read from the same grants query as the
/// permissions and cached as an "all permissions" flag, never as a key set, so new permissions are
/// covered without reloading.
/// </summary>
public sealed class PermissionServiceTenantAdminTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly PermissionServiceKit _kit;
    private readonly PermissionService _sut;

    public PermissionServiceTenantAdminTests()
    {
        _kit = new PermissionServiceKit(_tenantId);
        _sut = _kit.Create();
    }

    // --- TenantAdmin in the current tenant ---

    [Fact]
    public async Task HasPermissionAsync_TenantAdminInCurrentTenant_ReturnsTrue()
    {
        _kit.GivenGrants(_userId, TenantAdmin(_tenantId));

        Assert.True(await _sut.HasPermissionAsync(_userId, "any.permission"));
    }

    [Fact]
    public async Task HasAnyPermissionAsync_TenantAdminInCurrentTenant_ReturnsTrue()
    {
        _kit.GivenGrants(_userId, TenantAdmin(_tenantId));

        Assert.True(await _sut.HasAnyPermissionAsync(_userId, ["some.permission", "other.permission"]));
    }

    [Fact]
    public async Task HasPermissionAsync_TenantAdminInCurrentTenant_ReturnsTrueForAnyPermissionKey()
    {
        _kit.GivenGrants(_userId, TenantAdmin(_tenantId));

        Assert.True(await _sut.HasPermissionAsync(_userId, "settings.delete"));
        Assert.True(await _sut.HasPermissionAsync(_userId, "admin.manage-users"));
        Assert.True(await _sut.HasPermissionAsync(_userId, "billing.view-invoices"));
    }

    [Fact]
    public async Task HasPermissionAsync_TenantAdminWithDenyInTheSameTenant_ReturnsTrue()
    {
        // A TenantAdmin could remove the Deny, so it does not restrict them (GU-103 D5)
        _kit.GivenGrants(_userId, TenantAdmin(_tenantId), Deny(_tenantId, "docs.write", role: "Auditor"));

        Assert.True(await _sut.HasPermissionAsync(_userId, "docs.write"));
    }

    [Fact]
    public async Task HasPermissionAsync_OwnRoleNamedTenantAdmin_IsNotAnAdmin()
    {
        // GU-105: Admins are found by the built-in flag, never by name
        _kit.GivenGrants(_userId, Role(_tenantId, "TenantAdmin"));

        Assert.False(await _sut.HasPermissionAsync(_userId, "any.permission"));
    }

    // --- TenantAdmin of another tenant ---

    [Fact]
    public async Task HasPermissionAsync_TenantAdminInDifferentTenant_ReturnsFalse()
    {
        _kit.GivenGrants(_userId, TenantAdmin(Guid.NewGuid()));

        Assert.False(await _sut.HasPermissionAsync(_userId, "any.permission"));
    }

    [Fact]
    public async Task HasAnyPermissionAsync_TenantAdminInDifferentTenant_ReturnsFalse()
    {
        _kit.GivenGrants(_userId, TenantAdmin(Guid.NewGuid()));

        Assert.False(await _sut.HasAnyPermissionAsync(_userId, ["some.permission", "other.permission"]));
    }

    // --- Other roles ---

    [Fact]
    public async Task HasPermissionAsync_UserHasRegularRoleButNotTenantAdmin_ReturnsFalse()
    {
        _kit.GivenGrants(_userId, Role(_tenantId, "Editor"), Role(_tenantId, "Viewer"));

        Assert.False(await _sut.HasPermissionAsync(_userId, "some.ungranted.permission"));
    }

    [Fact]
    public async Task HasAnyPermissionAsync_UserHasRegularRoleButNotTenantAdmin_ReturnsFalse()
    {
        _kit.GivenGrants(_userId, Role(_tenantId, "Manager"));

        Assert.False(await _sut.HasAnyPermissionAsync(_userId, ["admin.manage", "billing.view"]));
    }

    [Fact]
    public async Task HasPermissionAsync_NoRolesAtAll_ReturnsFalse()
    {
        Assert.False(await _sut.HasPermissionAsync(_userId, "any.permission"));
    }

    // --- One query, cached as a flag ---

    [Fact]
    public async Task HasPermissionAsync_TenantAdmin_ReadsGrantsOnceForManyKeys()
    {
        _kit.GivenGrants(_userId, TenantAdmin(_tenantId));

        await _sut.HasPermissionAsync(_userId, "a.b");
        await _sut.HasPermissionAsync(_userId, "c.d");
        await _sut.HasAnyPermissionAsync(_userId, ["e.f"]);

        await _kit.UserRoles.Received(1).GetScopedGrantsAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<IReadOnlyCollection<GroundUp.Auth.Core.Dtos.ImplicitGrantCandidate>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task HasPermissionAsync_TenantAdmin_CachesTheFlagNotAKeySet()
    {
        _kit.GivenGrants(_userId, TenantAdmin(_tenantId));

        await _sut.HasPermissionAsync(_userId, "any.permission");

        Assert.True(_kit.Cache.TryGetValue($"permissions:{_userId}:{_tenantId}", out CachedPermissions? cached));
        Assert.True(cached!.Permissions.AllowAll);
        Assert.Empty(cached.Permissions.Allowed);
    }

    [Fact]
    public async Task HasPermissionAsync_TenantAdminRemovedAndUserBumped_ReturnsFalse()
    {
        _kit.GivenGrants(_userId, TenantAdmin(_tenantId));
        Assert.True(await _sut.HasPermissionAsync(_userId, "any.permission"));

        _kit.GivenGrants(_userId);
        _kit.Versions.BumpUser(_userId);

        Assert.False(await _sut.HasPermissionAsync(_userId, "any.permission"));
    }

    // --- No tenant (e.g., pending selection): the current scope is System ---

    [Fact]
    public async Task HasPermissionAsync_Tenantless_TenantAdminDoesNotCount()
    {
        _kit.GivenCurrentScope(SystemScope);
        _kit.GivenGrants(_userId, TenantAdmin(_tenantId));

        Assert.False(await _sut.HasPermissionAsync(_userId, "any.permission"));
    }
}
