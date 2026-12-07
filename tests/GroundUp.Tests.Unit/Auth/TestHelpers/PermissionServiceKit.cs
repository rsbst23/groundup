using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.TestHelpers;

/// <summary>
/// Substitutes and builders for <see cref="PermissionService"/> tests (GU-103, GU-105). Levels: System,
/// Tenant (inherits roles, nests) and Workspace (does not inherit). Every tenant's chain is the tenant
/// then System unless <see cref="GivenChain"/> says otherwise. The grants substitute answers like the
/// repository: the configured grants whose scope is among the requested ones.
/// </summary>
internal sealed class PermissionServiceKit
{
    public static readonly Guid SystemLevelId = new("10000000-0000-0000-0000-000000000001");
    public static readonly Guid TenantLevelId = new("10000000-0000-0000-0000-000000000002");
    public static readonly Guid WorkspaceLevelId = new("10000000-0000-0000-0000-000000000003");

    public static readonly ScopeRef SystemScope = new(SystemLevelId, ScopeIds.System);

    private static readonly IReadOnlyList<ScopeLevelDto> Levels =
    [
        new(SystemLevelId, ScopeLevelKeys.System, "System", null, null, false, false, 0),
        new(TenantLevelId, ScopeLevelKeys.Tenant, "Tenant", null, SystemLevelId, true, true, 1),
        new(WorkspaceLevelId, "workspace", "Workspace", null, TenantLevelId, false, false, 2)
    ];

    private readonly Dictionary<Guid, List<ScopedGrantDto>> _grants = new();
    private readonly Dictionary<Guid, ScopeChain?> _chains = new();

    public PermissionServiceKit(Guid currentTenantId)
    {
        GivenCurrentScope(currentTenantId == Guid.Empty ? SystemScope : Tenant(currentTenantId));
        LevelRegistry.GetAllAsync(Arg.Any<CancellationToken>()).Returns(Levels);
        UserRoles.IsSystemAdminAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);
        UserRoles.GetSystemRolesForUserAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserRoleDto>>.Ok([]));
        UserRoles.GetScopedGrantsAsync(Arg.Any<Guid>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var userId = call.ArgAt<Guid>(0);
                var scopes = call.ArgAt<IReadOnlyCollection<Guid>>(1).ToHashSet();
                var rows = _grants.TryGetValue(userId, out var list) ? list.Where(g => scopes.Contains(g.ScopeId)).ToList() : [];
                return OperationResult<List<ScopedGrantDto>>.Ok(rows);
            });
        Chains.GetChainAsync(Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>())
            .Returns(call => DefaultChain(call.ArgAt<ScopeRef>(0)));
    }

    public IUserRoleRepository UserRoles { get; } = Substitute.For<IUserRoleRepository>();

    public IScopeChainService Chains { get; } = Substitute.For<IScopeChainService>();

    public IScopeLevelRegistry LevelRegistry { get; } = Substitute.For<IScopeLevelRegistry>();

    public ICurrentScope CurrentScope { get; } = Substitute.For<ICurrentScope>();

    public IMemoryCache Cache { get; } = new MemoryCache(new MemoryCacheOptions());

    public PermissionCacheVersions Versions { get; } = new();

    public PermissionService Create() => new(
        UserRoles, Chains, LevelRegistry, CurrentScope, Cache,
        Options.Create(new AuthOptions { PermissionCacheTtlMinutes = 15 }), Versions);

    public static ScopeRef Tenant(Guid tenantId) => new(TenantLevelId, tenantId);

    public static ScopeRef Workspace(Guid workspaceId) => new(WorkspaceLevelId, workspaceId);

    /// <summary>Sets the current scope (what <c>HasPermissionAsync</c> checks at).</summary>
    public void GivenCurrentScope(ScopeRef? scope) => CurrentScope.GetAsync(Arg.Any<CancellationToken>()).Returns(scope);

    /// <summary>Replaces the user's grants.</summary>
    public void GivenGrants(Guid userId, params ScopedGrantDto[] grants) => _grants[userId] = grants.ToList();

    /// <summary>Makes the user a System Admin.</summary>
    public void GivenSystemAdmin(Guid userId)
        => UserRoles.IsSystemAdminAsync(userId, Arg.Any<CancellationToken>()).Returns(true);

    /// <summary>Sets a tenant's chain of tenants (the tenant first, then its parents); System is added on top.</summary>
    public void GivenChain(params Guid[] tenants)
        => _chains[tenants[0]] = TenantChain(tenants);

    /// <summary>A workspace under the given tenant chain (the workspace's tenant first).</summary>
    public void GivenWorkspace(Guid workspaceId, params Guid[] tenants)
    {
        var tenantChain = TenantChain(tenants);
        var node = new ScopeNode(Workspace(workspaceId), "workspace", "Workspace " + workspaceId, tenantChain.Scope.Scope);
        _chains[workspaceId] = new ScopeChain([node, .. tenantChain.Nodes]);
    }

    /// <summary>The scope has no chain (unknown, or a broken chain).</summary>
    public void GivenNoChain(Guid scopeId) => _chains[scopeId] = null;

    public static ScopedGrantDto Allow(Guid scopeId, string key, string role = "Editor", string policy = "Editors")
        => Grant(scopeId, role, false, policy, key, PermissionEffect.Allow);

    public static ScopedGrantDto Deny(Guid scopeId, string key, string role = "Editor", string policy = "Limits")
        => Grant(scopeId, role, false, policy, key, PermissionEffect.Deny);

    /// <summary>A role with no policies.</summary>
    public static ScopedGrantDto Role(Guid scopeId, string role)
        => Grant(scopeId, role, false, null, null, null);

    /// <summary>The built-in Admin role assigned at <paramref name="scopeId"/> (a tenant's Admin, typically).</summary>
    public static ScopedGrantDto TenantAdmin(Guid scopeId)
        => Grant(scopeId, "TenantAdmin", true, null, null, null);

    private static ScopedGrantDto Grant(Guid scopeId, string role, bool isBuiltIn, string? policy, string? key, PermissionEffect? effect)
    {
        var levelId = LevelOf(scopeId);
        return new ScopedGrantDto(
            levelId,
            scopeId,
            isBuiltIn ? StableId(Guid.Empty, "admin:" + levelId) : StableId(scopeId, "role:" + role),
            role,
            isBuiltIn,
            levelId,
            policy is null ? null : StableId(scopeId, "policy:" + policy),
            policy,
            key,
            effect);
    }

    private static Guid LevelOf(Guid scopeId) => scopeId == ScopeIds.System ? SystemLevelId : TenantLevelId;

    private ScopeChain? DefaultChain(ScopeRef scope)
    {
        if (_chains.TryGetValue(scope.ScopeId, out var chain))
        {
            return chain;
        }

        return scope.ScopeId == ScopeIds.System
            ? new ScopeChain([SystemNode])
            : TenantChain([scope.ScopeId]);
    }

    private static readonly ScopeNode SystemNode = new(SystemScope, ScopeLevelKeys.System, "System", null);

    private static ScopeChain TenantChain(IReadOnlyList<Guid> tenants)
    {
        var nodes = new List<ScopeNode>();
        for (var i = 0; i < tenants.Count; i++)
        {
            var parent = i + 1 < tenants.Count ? Tenant(tenants[i + 1]) : SystemScope;
            nodes.Add(new ScopeNode(Tenant(tenants[i]), ScopeLevelKeys.Tenant, "Tenant " + tenants[i], parent));
        }

        nodes.Add(SystemNode);
        return new ScopeChain(nodes);
    }

    // Stable ids per (scope, name), so rows of one role or policy share ids
    private static Guid StableId(Guid scopeId, string name)
    {
        var bytes = scopeId.ToByteArray();
        var hash = System.Security.Cryptography.MD5.HashData(System.Text.Encoding.UTF8.GetBytes(name));
        for (var i = 0; i < 16; i++)
        {
            bytes[i] ^= hash[i];
        }

        return new Guid(bytes);
    }
}
