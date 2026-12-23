using System.Linq.Expressions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Repositories.Mappers;
using GroundUp.Auth.Repositories.Scopes;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Repositories;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Repositories;

/// <summary>
/// Repository implementation for Policy entities, limited to the policies the current tenant owns,
/// and provides junction management methods for assigning and removing permissions via the
/// PolicyPermission junction table.
/// </summary>
public sealed class PolicyRepository : TenantScopedRepository<Policy, PolicyDto>, IPolicyRepository
{
    private static readonly string[] KeptOnUpdate = [nameof(Policy.OwnerLevelId), nameof(Policy.OwnerScopeId)];

    /// <summary>
    /// Initializes a new instance of <see cref="PolicyRepository"/>.
    /// </summary>
    /// <param name="context">The EF Core database context.</param>
    /// <param name="tenantContext">Provides the current tenant identity for automatic filtering.</param>
    /// <param name="levels">The System and Tenant level ids.</param>
    /// <param name="currentScope">
    /// The request's current scope (GU-105 task 8). Optional: without it (repositories built by hand)
    /// the repository works at the current tenant.
    /// </param>
    public PolicyRepository(DbContext context, ITenantContext tenantContext, AuthScopeLevels levels, ICurrentScope? currentScope = null)
        : base(context, tenantContext, levels, AuthPolicyMapper.ToDto, AuthPolicyMapper.ToEntity)
    {
        _currentScope = currentScope;
    }

    private readonly ICurrentScope? _currentScope;

    /// <inheritdoc />
    /// <remarks>GU-105 task 8: the request's current scope, so policies are managed at any scope.</remarks>
    protected override async Task<ScopeRef?> CurrentScopeAsync(CancellationToken cancellationToken)
        => _currentScope is null
            ? await base.CurrentScopeAsync(cancellationToken)
            : await _currentScope.GetAsync(cancellationToken);

    /// <inheritdoc />
    protected override IReadOnlyList<string> ScopeProperties => KeptOnUpdate;

    /// <inheritdoc />
    protected override Expression<Func<Policy, bool>> TenantFilter(Guid tenantId, Guid tenantLevelId)
        => p => p.OwnerScopeId == tenantId;

    /// <inheritdoc />
    protected override void StampScope(Policy entity, Guid tenantId, Guid tenantLevelId)
    {
        entity.OwnerLevelId = tenantLevelId;
        entity.OwnerScopeId = tenantId;
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<PermissionDto>>> GetPermissionsForPolicyAsync(
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        var policyResult = await GetByIdAsync(policyId, cancellationToken);

        if (!policyResult.Success)
            return OperationResult<List<PermissionDto>>.NotFound();

        var permissions = await Context.Set<PolicyPermission>()
            .AsNoTracking()
            .Where(pp => pp.PolicyId == policyId)
            .Select(pp => pp.Permission)
            .ToListAsync(cancellationToken);

        var dtos = permissions.Select(AuthPermissionMapper.ToDto).ToList();
        return OperationResult<List<PermissionDto>>.Ok(dtos);
    }

    /// <inheritdoc />
    public async Task<OperationResult> AssignPermissionAsync(
        Guid policyId,
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        // Verify policy exists and belongs to current tenant (via tenant-scoped GetByIdAsync)
        var policyResult = await GetByIdAsync(policyId, cancellationToken);
        if (!policyResult.Success)
            return OperationResult.NotFound();

        // Verify permission exists (permissions are global — no tenant check needed)
        var permission = await Context.Set<Permission>()
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == permissionId, cancellationToken);

        if (permission is null)
            return OperationResult.NotFound();

        // Check if already assigned (idempotent)
        var existingAssignment = await Context.Set<PolicyPermission>()
            .AsNoTracking()
            .FirstOrDefaultAsync(pp => pp.PolicyId == policyId && pp.PermissionId == permissionId, cancellationToken);

        if (existingAssignment is not null)
            return OperationResult.Ok();

        // Create new junction record
        var policyPermission = new PolicyPermission
        {
            PolicyId = policyId,
            PermissionId = permissionId
        };

        Context.Set<PolicyPermission>().Add(policyPermission);

        try
        {
            await Context.SaveChangesAsync(cancellationToken);
            return OperationResult.Ok();
        }
        catch (DbUpdateException)
        {
            DiscardRejectedChanges(policyPermission);
            return OperationResult.Fail(
                "A conflict occurred while assigning the permission.",
                409,
                ErrorCodes.Conflict);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult> RemovePermissionAsync(
        Guid policyId,
        Guid permissionId,
        CancellationToken cancellationToken = default)
    {
        // Verify policy exists and belongs to current tenant
        var policyResult = await GetByIdAsync(policyId, cancellationToken);
        if (!policyResult.Success)
            return OperationResult.NotFound();

        var policyPermission = await Context.Set<PolicyPermission>()
            .FirstOrDefaultAsync(pp => pp.PolicyId == policyId && pp.PermissionId == permissionId, cancellationToken);

        if (policyPermission is null)
            return OperationResult.NotFound();

        Context.Set<PolicyPermission>().Remove(policyPermission);

        try
        {
            await Context.SaveChangesAsync(cancellationToken);
            return OperationResult.Ok();
        }
        catch (DbUpdateException)
        {
            DiscardRejectedChanges(policyPermission);
            return OperationResult.Fail(
                "A conflict occurred while removing the permission assignment.",
                409,
                ErrorCodes.Conflict);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<TenantPolicyDto>>> ListAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        if (await CurrentScopeAsync(cancellationToken) is not { } scope)
        {
            return OperationResult<PaginatedData<TenantPolicyDto>>.Fail(TenantRequiredMessage, 403, ErrorCodes.TenantRequired);
        }

        var tenantId = scope.ScopeId;

        // Only the tenant's own roles count (links to another tenant's role exist only in hand-edited data)
        Expression<Func<Policy, int>> roleCount = p => p.RolePolicies.Count(rp => rp.Role.OwnerScopeId == tenantId);
        var options = new ListQueryOptions<Policy>
        {
            Fields = new ListFieldMap<Policy>()
                .Sort("name", p => p.Name)
                .Sort("roleCount", roleCount)
                .Sort("permissionCount", p => p.PolicyPermissions.Count(pp => pp.Effect == PermissionEffect.Allow))
                .Sort("deniedCount", p => p.PolicyPermissions.Count(pp => pp.Effect == PermissionEffect.Deny))
                .Search(p => p.Name, p => p.Description),
            DefaultOrder = q => q.OrderBy(p => p.Name),
            TieBreaker = p => p.Id
        };

        var page = await DbSet.AsNoTracking()
            .Where(p => p.OwnerScopeId == tenantId)
            .ToPagedListAsync(
                filterParams,
                p => new
                {
                    p.Id,
                    p.Name,
                    p.Description,
                    Keys = p.PolicyPermissions.Where(pp => pp.Effect == PermissionEffect.Allow).Select(pp => pp.Permission.Key).OrderBy(k => k).ToList(),
                    DeniedKeys = p.PolicyPermissions.Where(pp => pp.Effect == PermissionEffect.Deny).Select(pp => pp.Permission.Key).OrderBy(k => k).ToList(),
                    RoleCount = p.RolePolicies.Count(rp => rp.Role.OwnerScopeId == tenantId)
                },
                options,
                cancellationToken);

        return OperationResult<PaginatedData<TenantPolicyDto>>.Ok(new PaginatedData<TenantPolicyDto>
        {
            Items = page.Items.Select(r => new TenantPolicyDto(r.Id, r.Name, r.Description, r.Keys, r.RoleCount, r.DeniedKeys)).ToList(),
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalRecords = page.TotalRecords
        });
    }

    /// <inheritdoc />
    public async Task<OperationResult<PolicyDetailDto>> GetDetailAsync(
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        if (await CurrentScopeAsync(cancellationToken) is not { } scope)
        {
            return OperationResult<PolicyDetailDto>.Fail(TenantRequiredMessage, 403, ErrorCodes.TenantRequired);
        }

        return await GetDetailCoreAsync(policyId, [scope.ScopeId], cancellationToken);
    }

    /// <inheritdoc />
    public Task<OperationResult<PolicyDetailDto>> GetDetailAsync(
        Guid policyId,
        ScopeChain chain,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);
        return GetDetailCoreAsync(policyId, ScopedQueries.ScopeIdsOf(chain), cancellationToken);
    }

    /// <inheritdoc />
    public async Task<bool> IsUsedBelowSystemAsync(Guid policyId, CancellationToken cancellationToken = default)
    {
        var systemLevelId = await Levels.SystemLevelIdAsync(cancellationToken);
        return await Context.Set<RolePolicy>()
            .AnyAsync(rp => rp.PolicyId == policyId && rp.Role.AssignableLevelId != systemLevelId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PermissionPolicyIdsDto>> GetPolicyIdsForPermissionAsync(
        string permissionKey,
        IReadOnlyCollection<Guid> ownerScopeIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionKey);
        ArgumentNullException.ThrowIfNull(ownerScopeIds);
        var scopeIds = ownerScopeIds.Distinct().ToList();
        if (scopeIds.Count == 0)
        {
            return OperationResult<PermissionPolicyIdsDto>.Ok(new PermissionPolicyIdsDto([], []));
        }

        var rows = await (
            from link in Context.Set<PolicyPermission>().AsNoTracking()
            join policy in Context.Set<Policy>() on link.PolicyId equals policy.Id
            join permission in Context.Set<Permission>() on link.PermissionId equals permission.Id
            where permission.Key == permissionKey && scopeIds.Contains(policy.OwnerScopeId)
            select new { link.PolicyId, link.Effect })
            .ToListAsync(cancellationToken);
        return OperationResult<PermissionPolicyIdsDto>.Ok(new PermissionPolicyIdsDto(
            rows.Where(r => r.Effect == PermissionEffect.Allow).Select(r => r.PolicyId).Distinct().ToList(),
            rows.Where(r => r.Effect == PermissionEffect.Deny).Select(r => r.PolicyId).Distinct().ToList()));
    }

    /// <summary>
    /// The policy when it is owned at one of <paramref name="ownerScopeIds"/>, with its permissions and
    /// the roles owned at those scopes that use it. SYSTEM BYPASS: the scopes are explicit.
    /// </summary>
    private async Task<OperationResult<PolicyDetailDto>> GetDetailCoreAsync(
        Guid policyId,
        IReadOnlyCollection<Guid> ownerScopeIds,
        CancellationToken cancellationToken)
    {
        var policy = await DbSet.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == policyId && ownerScopeIds.Contains(p.OwnerScopeId), cancellationToken);
        if (policy is null)
        {
            return OperationResult<PolicyDetailDto>.NotFound("Policy not found.");
        }

        var permissions = await Context.Set<PolicyPermission>().AsNoTracking()
            .Where(pp => pp.PolicyId == policyId)
            .OrderBy(pp => pp.Permission.Key)
            .Select(pp => new PolicyPermissionEntryDto(
                pp.Permission.Id, pp.Permission.Key, pp.Permission.Name, pp.Permission.Description, pp.Permission.Module,
                pp.Permission.Resource, pp.Permission.AccessLevel,
                pp.Permission.Requires,
                pp.Effect))
            .ToListAsync(cancellationToken);

        var roles = await Context.Set<RolePolicy>().AsNoTracking()
            .Where(rp => rp.PolicyId == policyId && ownerScopeIds.Contains(rp.Role.OwnerScopeId))
            .Select(rp => new { rp.Role.Id, rp.Role.Name })
            .OrderBy(r => r.Name)
            .ToListAsync(cancellationToken);

        return OperationResult<PolicyDetailDto>.Ok(new PolicyDetailDto(
            policy.Id,
            policy.Name,
            policy.Description,
            permissions,
            roles.Select(r => new EntityRefDto(r.Id, r.Name)).ToList(),
            policy.OwnerScopeId));
    }

    /// <inheritdoc />
    public async Task<OperationResult<PolicyPermissionChangesDto>> ReplacePermissionsAsync(
        Guid policyId,
        IReadOnlyDictionary<Guid, PermissionEffect> permissions,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(permissions);

        var policyResult = await GetByIdAsync(policyId, cancellationToken);
        if (!policyResult.Success)
        {
            return policyResult.AsFailure<PolicyPermissionChangesDto>();
        }

        var links = Context.Set<PolicyPermission>();
        var existing = await links.Where(pp => pp.PolicyId == policyId).ToListAsync(cancellationToken);
        var existingIds = existing.Select(pp => pp.PermissionId).ToHashSet();

        var toRemove = existing.Where(pp => !permissions.ContainsKey(pp.PermissionId)).ToList();
        var toChange = existing
            .Where(pp => permissions.TryGetValue(pp.PermissionId, out var effect) && pp.Effect != effect)
            .ToList();
        var toAdd = permissions
            .Where(p => !existingIds.Contains(p.Key))
            .Select(p => new PolicyPermission { PolicyId = policyId, PermissionId = p.Key, Effect = p.Value })
            .ToList();

        if (toRemove.Count == 0 && toAdd.Count == 0 && toChange.Count == 0)
        {
            return OperationResult<PolicyPermissionChangesDto>.Ok(new PolicyPermissionChangesDto([], []));
        }

        // The effect changes in place: the link keeps its id (GU-103)
        var previousEffects = toChange.ToDictionary(pp => pp.Id, pp => pp.Effect);
        foreach (var link in toChange)
        {
            link.Effect = permissions[link.PermissionId];
        }

        links.RemoveRange(toRemove);
        links.AddRange(toAdd);

        try
        {
            await Context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            foreach (var link in toAdd.Concat(toRemove))
            {
                DiscardRejectedChanges(link);
            }

            foreach (var link in toChange)
            {
                link.Effect = previousEffects[link.Id];
                DiscardRejectedChanges(link);
            }

            return OperationResult<PolicyPermissionChangesDto>.Fail(
                "The policy's permissions were changed at the same time. Try again.",
                409,
                ErrorCodes.Conflict);
        }

        return OperationResult<PolicyPermissionChangesDto>.Ok(new PolicyPermissionChangesDto(
            toAdd.Select(ToLinkDto).ToList(),
            toRemove.Select(ToLinkDto).ToList(),
            toChange.Select(ToLinkDto).ToList()));
    }

    /// <inheritdoc />
    /// <remarks>
    /// A policy still used by a role cannot be deleted (the foreign key restricts it, GU-96). That
    /// rejection is returned as 409 <c>CONFLICT</c> instead of an exception. The policy's permission
    /// links are deleted with it.
    /// </remarks>
    public override async Task<OperationResult> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.DeleteAsync(id, cancellationToken);
        }
        catch (DbUpdateException)
        {
            foreach (var entry in Context.ChangeTracker.Entries<Policy>().Where(e => e.Entity.Id == id).ToList())
            {
                DiscardRejectedChanges(entry.Entity);
            }

            return OperationResult.Fail(
                "The policy is still used by a role and cannot be deleted.",
                409,
                ErrorCodes.Conflict);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<ScopedPolicyDto>>> ListAtAsync(
        ScopeChain chain,
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(filterParams);
        return OperationResult<PaginatedData<ScopedPolicyDto>>.Ok(await ListAtCoreAsync(chain, filterParams, onlyPolicyId: null, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<OperationResult<ScopedPolicyDto>> GetAtAsync(
        Guid policyId,
        ScopeChain chain,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var page = await ListAtCoreAsync(chain, new FilterParams { PageSize = 1 }, policyId, cancellationToken);
        return page.Items.SingleOrDefault() is { } row
            ? OperationResult<ScopedPolicyDto>.Ok(row)
            : OperationResult<ScopedPolicyDto>.NotFound("Policy not found.");
    }

    private async Task<PaginatedData<ScopedPolicyDto>> ListAtCoreAsync(
        ScopeChain chain,
        FilterParams filterParams,
        Guid? onlyPolicyId,
        CancellationToken cancellationToken)
    {
        var scopeId = chain.Scope.Scope.ScopeId;

        // The roles that count are those visible at the scope (owned on the chain)
        var chainIds = ScopedQueries.ScopeIdsOf(chain);
        var levelKeys = await Levels.KeysAsync(cancellationToken);
        var levelIdsByKey = levelKeys.ToDictionary(kv => kv.Value, kv => kv.Key, StringComparer.Ordinal);
        Expression<Func<Policy, int>> roleCount = p => p.RolePolicies.Count(rp => chainIds.Contains(rp.Role.OwnerScopeId));
        var options = new ListQueryOptions<Policy>
        {
            Fields = new ListFieldMap<Policy>()
                .Sort("name", p => p.Name)
                .Sort("roleCount", roleCount)
                .Sort("permissionCount", p => p.PolicyPermissions.Count(pp => pp.Effect == PermissionEffect.Allow))
                .Sort("deniedCount", p => p.PolicyPermissions.Count(pp => pp.Effect == PermissionEffect.Deny))
                .Filter("ownerLevel", p => p.OwnerLevelId)
                .Search(p => p.Name, p => p.Description),
            DefaultOrder = q => q.OrderBy(p => p.Name),
            TieBreaker = p => p.Id
        };

        if (filterParams.Filters.TryGetValue("ownerLevel", out var ownerLevelKey))
        {
            filterParams = filterParams with
            {
                Filters = new Dictionary<string, string>(filterParams.Filters)
                {
                    ["ownerLevel"] = (levelIdsByKey.TryGetValue(ownerLevelKey, out var id) ? id : Guid.Empty).ToString()
                }
            };
        }

        var visible = DbSet.AsNoTracking().Where(ScopedQueries.PoliciesVisibleAt(chain));
        if (onlyPolicyId is { } only)
        {
            visible = visible.Where(p => p.Id == only);
        }

        var page = await visible.ToPagedListAsync(
            filterParams,
            p => new
            {
                p.Id,
                p.Name,
                p.Description,
                p.OwnerScopeId,
                Keys = p.PolicyPermissions.Where(pp => pp.Effect == PermissionEffect.Allow).Select(pp => pp.Permission.Key).OrderBy(k => k).ToList(),
                DeniedKeys = p.PolicyPermissions.Where(pp => pp.Effect == PermissionEffect.Deny).Select(pp => pp.Permission.Key).OrderBy(k => k).ToList(),
                RoleCount = p.RolePolicies.Count(rp => chainIds.Contains(rp.Role.OwnerScopeId))
            },
            options,
            cancellationToken);

        var owners = chain.Nodes.ToDictionary(n => n.Scope.ScopeId);
        return new PaginatedData<ScopedPolicyDto>
        {
            Items = page.Items.Select(p =>
            {
                var owner = owners[p.OwnerScopeId];
                return new ScopedPolicyDto(
                    p.Id, p.Name, p.Description, p.Keys, p.DeniedKeys, p.RoleCount,
                    owner.LevelKey, owner.Scope.ScopeId, owner.Name, IsInherited: p.OwnerScopeId != scopeId);
            }).ToList(),
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalRecords = page.TotalRecords
        };
    }

    private const string TenantRequiredMessage = "A current tenant is required for this operation.";

    private static PolicyPermissionDto ToLinkDto(PolicyPermission link) => new(link.Id, link.PolicyId, link.PermissionId, link.Effect);
}
