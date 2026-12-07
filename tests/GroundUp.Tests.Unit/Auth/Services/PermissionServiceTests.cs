using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using Microsoft.Extensions.Caching.Memory;
using NSubstitute;
using static GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// <see cref="PermissionService"/> at the current scope: resolution from grants (one query), the
/// cache, Allow and Deny (GU-103), system roles.
/// </summary>
public sealed class PermissionServiceTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly PermissionServiceKit _kit;
    private readonly PermissionService _sut;

    public PermissionServiceTests()
    {
        _kit = new PermissionServiceKit(_tenantId);
        _sut = _kit.Create();
    }

    [Fact]
    public async Task GetUserPermissionsAsync_FirstCall_ReadsGrantsOfTheCurrentTenantAndSystemOnce()
    {
        _kit.GivenGrants(_userId, Allow(_tenantId, "settings.read"), Allow(_tenantId, "settings.write"));

        var result = await _sut.GetUserPermissionsAsync(_userId);

        Assert.Contains("settings.read", result);
        Assert.Contains("settings.write", result);
        await _kit.UserRoles.Received(1).GetScopedGrantsAsync(
            _userId, Arg.Is<IReadOnlyCollection<Guid>>(t => t.SequenceEqual(new[] { _tenantId, ScopeIds.System })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetUserPermissionsAsync_SecondCall_UsesCacheWithoutRepositoryCalls()
    {
        _kit.GivenGrants(_userId, Allow(_tenantId, "settings.read"));

        await _sut.GetUserPermissionsAsync(_userId);
        _kit.UserRoles.ClearReceivedCalls();
        var result = await _sut.GetUserPermissionsAsync(_userId);

        Assert.Contains("settings.read", result);
        await _kit.UserRoles.DidNotReceiveWithAnyArgs().GetScopedGrantsAsync(default, default!, default);
    }

    [Fact]
    public async Task GetUserPermissionsAsync_CacheKeyFormat_IsCorrect()
    {
        await _sut.GetUserPermissionsAsync(_userId);

        Assert.True(_kit.Cache.TryGetValue($"permissions:{_userId}:{_tenantId}", out CachedPermissions? cached));
        Assert.NotNull(cached);
    }

    [Fact]
    public async Task GetUserPermissionsAsync_ReturnedSetIsACopy()
    {
        _kit.GivenGrants(_userId, Allow(_tenantId, "settings.read"));

        var first = await _sut.GetUserPermissionsAsync(_userId);
        first.Add("injected.key");
        var second = await _sut.GetUserPermissionsAsync(_userId);

        Assert.DoesNotContain("injected.key", second);
    }

    [Fact]
    public async Task GetUserPermissionsAsync_UserHasNoRoles_ReturnsEmptySet()
    {
        Assert.Empty(await _sut.GetUserPermissionsAsync(_userId));
    }

    [Fact]
    public async Task GetUserPermissionsAsync_NoCurrentScope_ReturnsEmptyWithoutReading()
    {
        _kit.GivenCurrentScope(null);

        Assert.Empty(await _sut.GetUserPermissionsAsync(_userId));
        await _kit.UserRoles.DidNotReceiveWithAnyArgs().GetScopedGrantsAsync(default, default!, default);
    }

    [Fact]
    public async Task HasPermissionAsync_Tenantless_ChecksAtSystem()
    {
        _kit.GivenCurrentScope(SystemScope);
        _kit.GivenGrants(_userId, Allow(_tenantId, "docs.read"), Allow(ScopeIds.System, "docs.write"));

        Assert.False(await _sut.HasPermissionAsync(_userId, "docs.read"));
        Assert.True(await _sut.HasPermissionAsync(_userId, "docs.write"));
    }

    [Fact]
    public async Task GetUserPermissionsAsync_DeduplicatesOverlappingPermissions()
    {
        _kit.GivenGrants(_userId,
            Allow(_tenantId, "settings.read", role: "A", policy: "P1"),
            Allow(_tenantId, "settings.write", role: "A", policy: "P1"),
            Allow(_tenantId, "settings.read", role: "B", policy: "P2"),
            Allow(_tenantId, "admin.manage", role: "B", policy: "P2"));

        var result = await _sut.GetUserPermissionsAsync(_userId);

        Assert.Equal(3, result.Count);
    }

    [Fact]
    public async Task GetUserPermissionsAsync_DeniedKey_IsLeftOut()
    {
        _kit.GivenGrants(_userId, Allow(_tenantId, "docs.read"), Allow(_tenantId, "docs.write"), Deny(_tenantId, "docs.write"));

        var result = await _sut.GetUserPermissionsAsync(_userId);

        Assert.Equal(new[] { "docs.read" }, result);
    }

    [Fact]
    public async Task HasPermissionAsync_UserHasPermission_ReturnsTrue()
    {
        _kit.GivenGrants(_userId, Allow(_tenantId, "settings.read"));

        Assert.True(await _sut.HasPermissionAsync(_userId, "settings.read"));
    }

    [Fact]
    public async Task HasPermissionAsync_UserLacksPermission_ReturnsFalse()
    {
        Assert.False(await _sut.HasPermissionAsync(_userId, "settings.read"));
    }

    [Fact]
    public async Task HasPermissionAsync_AllowedAndDeniedByAnotherPolicy_ReturnsFalse()
    {
        _kit.GivenGrants(_userId,
            Allow(_tenantId, "docs.write", role: "Editor", policy: "Editors"),
            Deny(_tenantId, "docs.write", role: "Editor", policy: "Limits"));

        Assert.False(await _sut.HasPermissionAsync(_userId, "docs.write"));
    }

    [Fact]
    public async Task HasPermissionAsync_AllowedByOneRoleDeniedByAnother_ReturnsFalse()
    {
        _kit.GivenGrants(_userId,
            Allow(_tenantId, "docs.write", role: "Editor"),
            Deny(_tenantId, "docs.write", role: "Auditor"));

        Assert.False(await _sut.HasPermissionAsync(_userId, "docs.write"));
    }

    [Fact]
    public async Task HasPermissionAsync_OnlyDenied_ReturnsFalse()
    {
        _kit.GivenGrants(_userId, Deny(_tenantId, "docs.write"));

        Assert.False(await _sut.HasPermissionAsync(_userId, "docs.write"));
    }

    [Fact]
    public async Task HasPermissionAsync_GrantsOfAnotherTenant_DoNotCount()
    {
        _kit.GivenGrants(_userId, Allow(Guid.NewGuid(), "docs.read"));

        Assert.False(await _sut.HasPermissionAsync(_userId, "docs.read"));
    }

    [Fact]
    public async Task HasPermissionAsync_SystemAdminWithDeny_ReturnsTrueWithoutReadingGrants()
    {
        _kit.GivenSystemAdmin(_userId);
        _kit.GivenGrants(_userId, Deny(_tenantId, "docs.write"));

        Assert.True(await _sut.HasPermissionAsync(_userId, "docs.write"));
        await _kit.UserRoles.DidNotReceiveWithAnyArgs().GetScopedGrantsAsync(default, default!, default);
    }

    [Fact]
    public async Task HasAnyPermissionAsync_UserHasOneOfMany_ReturnsTrue()
    {
        _kit.GivenGrants(_userId, Allow(_tenantId, "settings.read"));

        Assert.True(await _sut.HasAnyPermissionAsync(_userId, ["settings.read", "settings.write"]));
    }

    [Fact]
    public async Task HasAnyPermissionAsync_OnlyOneDeniedOfTwoAllowed_ReturnsTrue()
    {
        _kit.GivenGrants(_userId, Allow(_tenantId, "a.read"), Allow(_tenantId, "b.read"), Deny(_tenantId, "a.read"));

        Assert.True(await _sut.HasAnyPermissionAsync(_userId, ["a.read", "b.read"]));
        Assert.False(await _sut.HasAnyPermissionAsync(_userId, ["a.read"]));
    }

    [Fact]
    public async Task HasAnyPermissionAsync_UserHasNone_ReturnsFalse()
    {
        Assert.False(await _sut.HasAnyPermissionAsync(_userId, ["settings.read", "settings.write"]));
    }

    [Fact]
    public async Task HasSystemRoleAsync_UserHasRole_ReturnsTrue()
    {
        GivenSystemRole("Admin");

        Assert.True(await _sut.HasSystemRoleAsync(_userId, "Admin"));
    }

    [Fact]
    public async Task HasSystemRoleAsync_CaseInsensitiveComparison_ReturnsTrue()
    {
        GivenSystemRole("Admin");

        Assert.True(await _sut.HasSystemRoleAsync(_userId, "admin"));
    }

    [Fact]
    public async Task HasSystemRoleAsync_UserLacksRole_ReturnsFalse()
    {
        Assert.False(await _sut.HasSystemRoleAsync(_userId, "Admin"));
    }

    [Fact]
    public async Task HasAnySystemRoleAsync_UserHasOneOfMany_ReturnsTrue()
    {
        GivenSystemRole("Admin");

        Assert.True(await _sut.HasAnySystemRoleAsync(_userId, ["Admin", "SuperAdmin"]));
    }

    [Fact]
    public async Task HasAnySystemRoleAsync_CaseInsensitiveComparison_ReturnsTrue()
    {
        GivenSystemRole("Admin");

        Assert.True(await _sut.HasAnySystemRoleAsync(_userId, ["ADMIN", "SUPERADMIN"]));
    }

    [Fact]
    public async Task HasAnySystemRoleAsync_UserHasNone_ReturnsFalse()
    {
        Assert.False(await _sut.HasAnySystemRoleAsync(_userId, ["Admin", "SuperAdmin"]));
    }

    [Fact]
    public async Task GetUserPermissionsAsync_GrantsReadFails_ReturnsEmptyAndDoesNotCache()
    {
        _kit.UserRoles.GetScopedGrantsAsync(_userId, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(
                OperationResult<List<ScopedGrantDto>>.Fail("DB error", 500),
                OperationResult<List<ScopedGrantDto>>.Ok([Allow(_tenantId, "docs.read")]));

        Assert.Empty(await _sut.GetUserPermissionsAsync(_userId));
        Assert.Contains("docs.read", await _sut.GetUserPermissionsAsync(_userId));
    }

    [Fact]
    public async Task GetUserPermissionsAsync_RoleWithoutPolicies_GrantsNothing()
    {
        _kit.GivenGrants(_userId, Role(_tenantId, "Viewer"));

        Assert.Empty(await _sut.GetUserPermissionsAsync(_userId));
    }

    [Fact]
    public async Task GetUserPermissionsAsync_MultipleRolesMultiplePolicies_ResolvesAllPermissions()
    {
        _kit.GivenGrants(_userId,
            Allow(_tenantId, "orders.read", role: "R1", policy: "1A"),
            Allow(_tenantId, "orders.write", role: "R1", policy: "1A"),
            Allow(_tenantId, "customers.read", role: "R1", policy: "1B"),
            Allow(_tenantId, "settings.read", role: "R2", policy: "2A"),
            Allow(_tenantId, "settings.write", role: "R2", policy: "2A"),
            Allow(_tenantId, "reports.view", role: "R2", policy: "2B"));

        var result = await _sut.GetUserPermissionsAsync(_userId);

        Assert.Equal(
            new[] { "customers.read", "orders.read", "orders.write", "reports.view", "settings.read", "settings.write" },
            result.Order(StringComparer.Ordinal));
    }

    private void GivenSystemRole(string roleName)
        => _kit.UserRoles.GetSystemRolesForUserAsync(_userId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([new UserRoleDto(Guid.NewGuid(), _userId, Guid.NewGuid(), Guid.Empty, roleName)]));
}
