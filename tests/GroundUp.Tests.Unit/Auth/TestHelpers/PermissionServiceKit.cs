using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.TestHelpers;

/// <summary>
/// Substitutes and builders for <see cref="PermissionService"/> tests (GU-103). The grants
/// substitute answers like the repository: it returns the configured grants whose tenant is in the
/// requested list.
/// </summary>
internal sealed class PermissionServiceKit
{
    private readonly Dictionary<Guid, List<PermissionGrantDto>> _grants = new();

    public PermissionServiceKit(Guid currentTenantId)
    {
        TenantContext.TenantId.Returns(currentTenantId);
        UserRoles.GetSystemRolesForUserAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([]));
        UserRoles.GetGrantsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var userId = call.ArgAt<Guid>(0);
                var tenants = call.ArgAt<IReadOnlyCollection<Guid>>(1).ToHashSet();
                var rows = _grants.TryGetValue(userId, out var list) ? list.Where(g => tenants.Contains(g.TenantId)).ToList() : [];
                return OperationResult<List<PermissionGrantDto>>.Ok(rows);
            });
        Ancestry.GetChainAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<TenantChainDto>.Ok(new TenantChainDto([call.ArgAt<Guid>(0)], true)));
    }

    public IUserRoleRepository UserRoles { get; } = Substitute.For<IUserRoleRepository>();

    public ITenantAncestryQuery Ancestry { get; } = Substitute.For<ITenantAncestryQuery>();

    public ITenantContext TenantContext { get; } = Substitute.For<ITenantContext>();

    public IMemoryCache Cache { get; } = new MemoryCache(new MemoryCacheOptions());

    public PermissionCacheVersions Versions { get; } = new();

    public PermissionService Create() => new(
        UserRoles, Ancestry, TenantContext, Cache,
        Options.Create(new AuthOptions { PermissionCacheTtlMinutes = 15 }), Versions);

    /// <summary>Replaces the user's grants.</summary>
    public void GivenGrants(Guid userId, params PermissionGrantDto[] grants) => _grants[userId] = grants.ToList();

    /// <summary>Makes the user SuperAdmin.</summary>
    public void GivenSuperAdmin(Guid userId)
        => UserRoles.GetSystemRolesForUserAsync(userId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok(
                [new UserRoleDto(Guid.NewGuid(), userId, Guid.NewGuid(), AuthRoleNames.SystemTenantId, AuthRoleNames.SuperAdmin)]));

    /// <summary>Sets a tenant's chain (the tenant first).</summary>
    public void GivenChain(params Guid[] chain)
        => Ancestry.GetChainAsync(chain[0], Arg.Any<CancellationToken>())
            .Returns(OperationResult<TenantChainDto>.Ok(new TenantChainDto(chain, true)));

    public static PermissionGrantDto Allow(Guid tenantId, string key, string role = "Editor", string policy = "Editors")
        => new(tenantId, RoleIdFor(tenantId, role), role, PolicyIdFor(tenantId, policy), policy, key, PermissionEffect.Allow);

    public static PermissionGrantDto Deny(Guid tenantId, string key, string role = "Editor", string policy = "Limits")
        => new(tenantId, RoleIdFor(tenantId, role), role, PolicyIdFor(tenantId, policy), policy, key, PermissionEffect.Deny);

    /// <summary>A role with no policies (for TenantAdmin, typically).</summary>
    public static PermissionGrantDto Role(Guid tenantId, string role)
        => new(tenantId, RoleIdFor(tenantId, role), role, null, null, null, null);

    public static PermissionGrantDto TenantAdmin(Guid tenantId) => Role(tenantId, AuthRoleNames.TenantAdmin);

    // Stable ids per (tenant, name), so rows of one role or policy share ids
    private static Guid RoleIdFor(Guid tenantId, string role) => StableId(tenantId, "role:" + role);

    private static Guid PolicyIdFor(Guid tenantId, string policy) => StableId(tenantId, "policy:" + policy);

    private static Guid StableId(Guid tenantId, string name)
    {
        var bytes = tenantId.ToByteArray();
        var hash = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(name));
        for (var i = 0; i < 16; i++)
        {
            bytes[i] ^= hash[i];
        }

        return new Guid(bytes);
    }
}
