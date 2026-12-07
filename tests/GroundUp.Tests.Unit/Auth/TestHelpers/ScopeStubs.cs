using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.TestHelpers;

/// <summary>
/// Scope substitutes for the grant rules (GU-105 task 8): the System and Tenant levels of
/// <see cref="PermissionServiceKit"/>, chains where every tenant sits under System unless a parent is
/// given, and the callers' Admin roles and permissions as the policy reads them.
/// </summary>
internal static class ScopeStubs
{
    private static readonly IReadOnlyList<ScopeLevelDto> Levels =
    [
        new(PermissionServiceKit.SystemLevelId, ScopeLevelKeys.System, "System", null, null, false, false, 0),
        new(PermissionServiceKit.TenantLevelId, ScopeLevelKeys.Tenant, "Tenant", null, PermissionServiceKit.SystemLevelId, true, true, 1)
    ];

    /// <summary>A registry with the System and Tenant levels.</summary>
    public static IScopeLevelRegistry Registry()
    {
        var registry = Substitute.For<IScopeLevelRegistry>();
        registry.GetAllAsync(Arg.Any<CancellationToken>()).Returns(Levels);
        foreach (var level in Levels)
        {
            registry.GetAsync(level.Key, Arg.Any<CancellationToken>()).Returns(level);
            registry.GetAsync(level.Id, Arg.Any<CancellationToken>()).Returns(level);
        }

        return registry;
    }

    /// <summary>
    /// A chain service: System alone for the System scope; a tenant, its parents from
    /// <paramref name="parents"/> (child to parent), then System.
    /// </summary>
    public static IScopeChainService Chains(IReadOnlyDictionary<Guid, Guid>? parents = null)
    {
        var chains = Substitute.For<IScopeChainService>();
        chains.GetChainAsync(Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(call => ChainOf(call.ArgAt<ScopeRef>(0).ScopeId, parents));
        return chains;
    }

    /// <summary>The scope chain for a tenant (or System).</summary>
    public static ScopeChain ChainOf(Guid scopeId, IReadOnlyDictionary<Guid, Guid>? parents = null)
    {
        var system = new ScopeNode(PermissionServiceKit.SystemScope, ScopeLevelKeys.System, "System", null);
        if (scopeId == ScopeIds.System)
        {
            return new ScopeChain([system]);
        }

        var nodes = new List<ScopeNode>();
        var current = scopeId;
        while (true)
        {
            var hasParent = parents is not null && parents.TryGetValue(current, out _);
            var parent = hasParent ? PermissionServiceKit.Tenant(parents![current]) : PermissionServiceKit.SystemScope;
            nodes.Add(new ScopeNode(PermissionServiceKit.Tenant(current), ScopeLevelKeys.Tenant, "Tenant " + current, parent));
            if (!hasParent)
            {
                break;
            }

            current = parents![current];
        }

        nodes.Add(system);
        return new ScopeChain(nodes);
    }

    /// <summary>
    /// Makes <paramref name="roles"/> answer <c>GetAtAsync</c> like the repository, for the given roles:
    /// a built-in role of type System is the System Admin (assignable at System); another built-in role
    /// is the Tenant Admin (owned at System); any other role is owned at its <c>TenantId</c> and
    /// assignable at the Tenant level. A role is visible when its owner is on the chain and its level is
    /// not above the chain's scope.
    /// </summary>
    public static IRoleRepository WithScopedRoles(this IRoleRepository roles, params RoleDto[] known)
    {
        roles.GetAtAsync(Arg.Any<Guid>(), Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var role = known.FirstOrDefault(r => r.Id == call.ArgAt<Guid>(0));
                var chain = call.ArgAt<ScopeChain>(1);
                return role is not null && Scoped(role) is var scoped && IsVisible(scoped, chain)
                    ? GroundUp.Core.Results.OperationResult<ScopedRoleDto>.Ok(
                        scoped with { IsInherited = scoped.OwnerScopeId != chain.Scope.Scope.ScopeId })
                    : GroundUp.Core.Results.OperationResult<ScopedRoleDto>.NotFound();
            });
        return roles;
    }

    /// <summary>The caller holds the built-in Admin role at <paramref name="tenantId"/>.</summary>
    public static void GivenAdminAt(IUserRoleRepository userRoles, Guid userId, Guid tenantId)
        => userRoles.GetScopedGrantsAsync(userId, Arg.Is<IReadOnlyCollection<Guid>>(ids => ids.Contains(tenantId)), Arg.Any<CancellationToken>())
            .Returns(GroundUp.Core.Results.OperationResult<List<ScopedGrantDto>>.Ok(
                [PermissionServiceKit.TenantAdmin(tenantId)]));

    /// <summary>The caller holds <c>auth.roles.assign</c> at the tenant (or wherever, when null).</summary>
    public static void GivenAssignRight(IPermissionService permissions, Guid userId, Guid? tenantId = null)
        => permissions.HasPermissionAtScopeAsync(
                userId,
                GroundUp.Auth.Core.PermissionKeysAuth.RolesAssign,
                tenantId is { } t ? Arg.Is<ScopeRef>(s => s.ScopeId == t) : Arg.Any<ScopeRef>(),
                Arg.Any<CancellationToken>())
            .Returns(true);

    /// <summary>The caller holds <c>auth.scopes.manage-below</c> at the tenant (GU-105).</summary>
    public static void GivenManageBelow(IPermissionService permissions, Guid userId, Guid tenantId)
        => permissions.HasPermissionAtScopeAsync(
                userId,
                GroundUp.Auth.Core.PermissionKeysAuth.ScopesManageBelow,
                Arg.Is<ScopeRef>(s => s.ScopeId == tenantId),
                Arg.Any<CancellationToken>())
            .Returns(true);

    /// <summary>What the caller holds where their right to assign was found (the hold check).</summary>
    public static void GivenHolds(IPermissionService permissions, Guid userId, params string[] keys)
        => permissions.GetEffectivePermissionsAsync(userId, Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(new EffectivePermissionsReport(
                false, null, [],
                new EffectivePermissions(
                    false,
                    keys.ToHashSet(StringComparer.Ordinal),
                    new HashSet<string>(StringComparer.Ordinal),
                    new HashSet<Guid>(),
                    [])));

    private static ScopedRoleDto Scoped(RoleDto role)
    {
        var isSystemAdmin = role.IsSystem && role.RoleType == GroundUp.Auth.Core.Enums.RoleType.System;
        var owner = role.IsSystem ? ScopeIds.System : role.TenantId;
        return new ScopedRoleDto(
            role.Id, role.Name, role.Description, role.RoleType, role.IsSystem,
            isSystemAdmin ? ScopeLevelKeys.System : ScopeLevelKeys.Tenant,
            owner == ScopeIds.System ? ScopeLevelKeys.System : ScopeLevelKeys.Tenant,
            owner, "Owner", false, false, 0, 0, 0);
    }

    private static bool IsVisible(ScopedRoleDto role, ScopeChain chain)
    {
        var ownerOnChain = chain.Nodes.Any(n => n.Scope.ScopeId == role.OwnerScopeId);
        var levelNotAbove = role.AssignableLevelKey == ScopeLevelKeys.Tenant || chain.Scope.LevelKey == ScopeLevelKeys.System;
        return ownerOnChain && levelNotAbove;
    }
}
