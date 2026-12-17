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
/// Repository implementation for Role entities, limited to the current tenant's roles and provides
/// junction management methods for assigning and removing policies via the RolePolicy junction table.
/// <para>
/// GU-105 bridge: a tenant's roles are those it owns plus the built-in Tenant Admin (owned at System),
/// which is shown as a role of the current tenant.
/// </para>
/// </summary>
public sealed class RoleRepository : TenantScopedRepository<Role, RoleDto>, IRoleRepository
{
    private static readonly string[] KeptOnUpdate =
        [nameof(Role.OwnerLevelId), nameof(Role.OwnerScopeId), nameof(Role.AssignableLevelId), nameof(Role.IsBuiltIn)];

    /// <summary>
    /// Initializes a new instance of <see cref="RoleRepository"/>.
    /// </summary>
    /// <param name="context">The EF Core database context.</param>
    /// <param name="tenantContext">Provides the current tenant identity for automatic filtering.</param>
    /// <param name="levels">The System and Tenant level ids.</param>
    /// <param name="currentScope">
    /// The request's current scope (GU-105 task 8). Optional: without it (repositories built by hand)
    /// the repository works at the current tenant.
    /// </param>
    public RoleRepository(DbContext context, ITenantContext tenantContext, AuthScopeLevels levels, ICurrentScope? currentScope = null)
        : base(context, tenantContext, levels, role => ToDto(role, tenantContext.TenantId), AuthRoleMapper.ToEntity)
    {
        _currentScope = currentScope;
    }

    private readonly ICurrentScope? _currentScope;

    /// <inheritdoc />
    /// <remarks>
    /// GU-105 task 8: the request's current scope (the session's scope, else its tenant, else System),
    /// so roles are created, changed and deleted at System and at any level.
    /// </remarks>
    protected override async Task<ScopeRef?> CurrentScopeAsync(CancellationToken cancellationToken)
        => _currentScope is null
            ? await base.CurrentScopeAsync(cancellationToken)
            : await _currentScope.GetAsync(cancellationToken);

    /// <inheritdoc />
    protected override IReadOnlyList<string> ScopeProperties => KeptOnUpdate;

    /// <inheritdoc />
    protected override Expression<Func<Role, bool>> TenantFilter(Guid tenantId, Guid tenantLevelId)
        => r => r.OwnerScopeId == tenantId
            || (r.IsBuiltIn && r.OwnerScopeId == ScopeIds.System && r.AssignableLevelId == tenantLevelId);

    /// <inheritdoc />
    /// <remarks>Only roles the tenant owns; the built-in Tenant Admin is shared by every tenant.</remarks>
    protected override Expression<Func<Role, bool>> WriteFilter(Guid tenantId, Guid tenantLevelId)
        => r => r.OwnerScopeId == tenantId;

    /// <inheritdoc />
    protected override void StampScope(Role entity, Guid tenantId, Guid tenantLevelId)
    {
        entity.OwnerLevelId = tenantLevelId;
        entity.OwnerScopeId = tenantId;
        entity.AssignableLevelId = tenantLevelId;

        // Built-in roles are seeded at System (LevelAdminSeeder); a tenant never creates one
        entity.IsBuiltIn = false;
    }

    /// <summary>
    /// The DTO of a role. A built-in level Admin (owned at System, assignable below it) reports
    /// <paramref name="tenantId"/> (when set), so tenant code treats it as that tenant's role (GU-105
    /// bridge until task 6).
    /// </summary>
    private static RoleDto ToDto(Role role, Guid tenantId)
    {
        var dto = AuthRoleMapper.ToDto(role);
        return role.IsBuiltIn && role.OwnerLevelId != role.AssignableLevelId && tenantId != Guid.Empty
            ? dto with { TenantId = tenantId }
            : dto;
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<TenantRoleDto>>> ListAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        var tenantId = TenantContext.TenantId;
        var tenants = Context.Set<Tenant>();
        var rolePolicies = Context.Set<RolePolicy>();
        var memberships = Context.Set<Membership>();
        var userRoles = Context.Set<UserRole>();
        Expression<Func<Role, int>> policyCount = r => rolePolicies.Count(rp => rp.RoleId == r.Id);
        var options = new ListQueryOptions<Role>
        {
            Fields = new ListFieldMap<Role>()
                .Sort("name", r => r.Name)
                .SortAndFilter("roleType", r => r.RoleType)
                .Sort("policyCount", policyCount)
                .Sort("activeMemberCount", MemberCount(MembershipStatus.Active, tenantId))
                .Sort("pendingMemberCount", MemberCount(MembershipStatus.Pending, tenantId))
                .Filter("isSystem", r => r.IsBuiltIn)
                .Search(r => r.Name, r => r.Description),
            DefaultOrder = q => q.OrderBy(r => r.Name),
            TieBreaker = r => r.Id
        };

        // The counts repeat MemberCount's expression: a projection cannot call another expression.
        // Every listed role is the current tenant's (owned there, or the built-in Tenant Admin).
        return await GetAllAsync(
            filterParams,
            queryShaper: null,
            r => new TenantRoleDto(
                r.Id,
                r.Name,
                r.Description,
                r.RoleType,
                tenantId,
                r.IsBuiltIn,
                tenants.Where(t => t.Id == tenantId).Select(t => t.DefaultRoleId).FirstOrDefault() == r.Id,
                rolePolicies.Count(rp => rp.RoleId == r.Id),
                memberships.Count(m => m.ScopeId == tenantId && m.Status == MembershipStatus.Active
                    && userRoles.Any(ur => ur.UserId == m.UserId && ur.ScopeId == tenantId && ur.RoleId == r.Id)),
                memberships.Count(m => m.ScopeId == tenantId && m.Status == MembershipStatus.Pending
                    && userRoles.Any(ur => ur.UserId == m.UserId && ur.ScopeId == tenantId && ur.RoleId == r.Id)),
                null, null, null, false, null),
            options,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<RoleCountsDto>> GetCountsAsync(Guid roleId, CancellationToken cancellationToken = default)
    {
        var tenantId = TenantContext.TenantId;
        var memberships = Context.Set<Membership>();
        var userRoles = Context.Set<UserRole>();
        var counts = await (await TenantRowsAsync(DbSet.AsNoTracking(), cancellationToken))
            .Where(r => r.Id == roleId)
            .Select(r => new
            {
                Policies = Context.Set<RolePolicy>().Count(rp => rp.RoleId == r.Id),
                Active = memberships.Count(m => m.ScopeId == tenantId && m.Status == MembershipStatus.Active
                    && userRoles.Any(ur => ur.UserId == m.UserId && ur.ScopeId == tenantId && ur.RoleId == r.Id)),
                Pending = memberships.Count(m => m.ScopeId == tenantId && m.Status == MembershipStatus.Pending
                    && userRoles.Any(ur => ur.UserId == m.UserId && ur.ScopeId == tenantId && ur.RoleId == r.Id))
            })
            .FirstOrDefaultAsync(cancellationToken);

        return OperationResult<RoleCountsDto>.Ok(
            counts is null ? new RoleCountsDto(0, 0, 0) : new RoleCountsDto(counts.Policies, counts.Active, counts.Pending));
    }

    /// <summary>
    /// The distinct people holding the role (any source) whose membership of the tenant has
    /// <paramref name="status"/>. Memberships are unique per user and scope, so each person counts once.
    /// </summary>
    private Expression<Func<Role, int>> MemberCount(MembershipStatus status, Guid tenantId)
    {
        var memberships = Context.Set<Membership>();
        var userRoles = Context.Set<UserRole>();
        return r => memberships.Count(m => m.ScopeId == tenantId && m.Status == status
            && userRoles.Any(ur => ur.UserId == m.UserId && ur.ScopeId == tenantId && ur.RoleId == r.Id));
    }
    /// <inheritdoc />
    public async Task<OperationResult<List<PolicyDto>>> GetPoliciesForRoleAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var roleResult = await GetByIdAsync(roleId, cancellationToken);
        if (!roleResult.Success)
            return OperationResult<List<PolicyDto>>.NotFound();

        return await PoliciesOfAsync(roleId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<PolicyDto>>> GetPoliciesForRoleAsync(
        Guid roleId,
        ScopeChain chain,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);

        // SYSTEM BYPASS (GU-105 task 8): a role owned above the current scope is visible here, so the
        // check is against the chain's owner ids instead of the current tenant
        var ownerIds = OwnerIds(chain);
        var visible = await Context.Set<Role>()
            .AsNoTracking()
            .AnyAsync(r => r.Id == roleId && ownerIds.Contains(r.OwnerScopeId), cancellationToken);
        if (!visible)
            return OperationResult<List<PolicyDto>>.NotFound();

        return await PoliciesOfAsync(roleId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<RolePolicyDto>> AssignPolicyAsync(
        Guid roleId,
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        // Verify role exists and belongs to current tenant (via tenant-scoped GetByIdAsync)
        var roleResult = await GetByIdAsync(roleId, cancellationToken);
        if (!roleResult.Success)
            return OperationResult<RolePolicyDto>.NotFound();

        // The policy belongs to the same tenant as the role
        return await AssignPolicyCoreAsync(roleId, policyId, [roleResult.Data!.TenantId], cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<RolePolicyDto>> AssignPolicyAsync(
        Guid roleId,
        Guid policyId,
        ScopeChain chain,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);

        // The role is owned at the current scope (or is a built-in Admin there)
        var roleResult = await GetByIdAsync(roleId, cancellationToken);
        if (!roleResult.Success)
            return OperationResult<RolePolicyDto>.NotFound();

        // SYSTEM BYPASS (GU-105 Requirement 4.3): the policy may be owned at the scope or above it
        return await AssignPolicyCoreAsync(roleId, policyId, OwnerIds(chain), cancellationToken);
    }

    private static List<Guid> OwnerIds(ScopeChain chain) => chain.Nodes.Select(n => n.Scope.ScopeId).ToList();

    private async Task<OperationResult<List<PolicyDto>>> PoliciesOfAsync(Guid roleId, CancellationToken cancellationToken)
    {
        var policies = await Context.Set<RolePolicy>()
            .AsNoTracking()
            .Where(rp => rp.RoleId == roleId)
            .Select(rp => rp.Policy)
            .ToListAsync(cancellationToken);

        return OperationResult<List<PolicyDto>>.Ok(policies.Select(AuthPolicyMapper.ToDto).ToList());
    }

    /// <summary>Links the policy, which must be owned at one of <paramref name="policyOwnerIds"/>.</summary>
    private async Task<OperationResult<RolePolicyDto>> AssignPolicyCoreAsync(
        Guid roleId,
        Guid policyId,
        IReadOnlyCollection<Guid> policyOwnerIds,
        CancellationToken cancellationToken)
    {
        var policy = await Context.Set<Policy>()
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == policyId && policyOwnerIds.Contains(p.OwnerScopeId), cancellationToken);

        if (policy is null)
            return OperationResult<RolePolicyDto>.NotFound();

        // Check if already assigned (idempotent: 200 with the existing link)
        var existingAssignment = await Context.Set<RolePolicy>()
            .AsNoTracking()
            .FirstOrDefaultAsync(rp => rp.RoleId == roleId && rp.PolicyId == policyId, cancellationToken);

        if (existingAssignment is not null)
            return OperationResult<RolePolicyDto>.Ok(ToLinkDto(existingAssignment));

        // Create new junction record
        var rolePolicy = new RolePolicy
        {
            RoleId = roleId,
            PolicyId = policyId
        };

        Context.Set<RolePolicy>().Add(rolePolicy);

        try
        {
            await Context.SaveChangesAsync(cancellationToken);
            return OperationResult<RolePolicyDto>.Ok(ToLinkDto(rolePolicy), "Created", 201);
        }
        catch (DbUpdateException)
        {
            DiscardRejectedChanges(rolePolicy);
            return OperationResult<RolePolicyDto>.Fail(
                "A conflict occurred while assigning the policy.",
                409,
                ErrorCodes.Conflict);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult<RolePolicyDto>> RemovePolicyAsync(
        Guid roleId,
        Guid policyId,
        CancellationToken cancellationToken = default)
    {
        // Verify role exists and belongs to current tenant
        var roleResult = await GetByIdAsync(roleId, cancellationToken);
        if (!roleResult.Success)
            return OperationResult<RolePolicyDto>.NotFound();

        var rolePolicy = await Context.Set<RolePolicy>()
            .FirstOrDefaultAsync(rp => rp.RoleId == roleId && rp.PolicyId == policyId, cancellationToken);

        if (rolePolicy is null)
            return OperationResult<RolePolicyDto>.NotFound("The policy is not attached to this role.");

        Context.Set<RolePolicy>().Remove(rolePolicy);

        try
        {
            await Context.SaveChangesAsync(cancellationToken);
            return OperationResult<RolePolicyDto>.Ok(ToLinkDto(rolePolicy));
        }
        catch (DbUpdateException)
        {
            DiscardRejectedChanges(rolePolicy);
            return OperationResult<RolePolicyDto>.Fail(
                "A conflict occurred while removing the policy assignment.",
                409,
                ErrorCodes.Conflict);
        }
    }

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: queries the DbContext directly, without the current tenant filter, so the
    /// System Admin role (owned at System) can be found. The caller checks the role's tenant.
    /// </remarks>
    public Task<OperationResult<RoleDto>> FindByIdAnyTenantAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
        => FindByIdAnyTenantAsync(roleId, TenantContext.TenantId, cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: as the overload without a tenant. Only the Tenant level's built-in Admin reports
    /// <paramref name="tenantId"/>; the Admins of other levels (a team's, say) are not tenant roles.
    /// </remarks>
    public async Task<OperationResult<RoleDto>> FindByIdAnyTenantAsync(
        Guid roleId,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var role = await Context.Set<Role>()
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == roleId, cancellationToken);
        if (role is null)
        {
            return OperationResult<RoleDto>.NotFound("Role not found.");
        }

        var tenantLevelId = await Levels.TenantLevelIdAsync(cancellationToken);
        return OperationResult<RoleDto>.Ok(ToDto(role, role.AssignableLevelId == tenantLevelId ? tenantId : Guid.Empty));
    }

    /// <inheritdoc />
    public async Task<OperationResult<Guid>> FindSystemRoleIdAsync(string name, CancellationToken cancellationToken = default)
    {
        var normalized = name.Trim().ToLower();
        var id = await Context.Set<Role>()
            .AsNoTracking()
            .Where(r => r.OwnerScopeId == ScopeIds.System && r.Name.ToLower() == normalized)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(cancellationToken);
        return id is { } found ? OperationResult<Guid>.Ok(found) : OperationResult<Guid>.NotFound("Role not found.");
    }

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: targets <paramref name="tenantId"/> explicitly. The built-in Tenant Admin counts
    /// as one of the tenant's names, so no tenant role can take it.
    /// </remarks>
    public async Task<OperationResult<RoleDto>> GetByNameAsync(
        Guid tenantId,
        string name,
        CancellationToken cancellationToken = default)
    {
        var normalized = name.Trim().ToLower();
        var tenantLevelId = await Levels.TenantLevelIdAsync(cancellationToken);
        var role = await Context.Set<Role>()
            .AsNoTracking()
            .Where(TenantFilter(tenantId, tenantLevelId))
            .FirstOrDefaultAsync(r => r.Name.ToLower() == normalized, cancellationToken);

        if (role is null)
        {
            return OperationResult<RoleDto>.NotFound("Role not found.");
        }

        return OperationResult<RoleDto>.Ok(ToDto(role, tenantId));
    }

    /// <inheritdoc />
    public async Task<OperationResult<RoleDto>> AddAssignableAtAsync(
        RoleDto role, Guid assignableLevelId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(role);
        if (await CurrentScopeAsync(cancellationToken) is not { } scope)
        {
            return OperationResult<RoleDto>.Fail("A tenant must be selected.", 403, ErrorCodes.TenantRequired);
        }

        var entity = MapToEntity(role);
        StampScope(entity, scope.ScopeId, scope.LevelId);
        entity.AssignableLevelId = assignableLevelId;
        try
        {
            DbSet.Add(entity);
            await Context.SaveChangesAsync(cancellationToken);
            return OperationResult<RoleDto>.Ok(MapToDto(entity), "Created", 201);
        }
        catch (DbUpdateException)
        {
            DiscardRejectedChanges(entity);
            return OperationResult<RoleDto>.Fail("A conflict occurred while saving the entity.", 409, ErrorCodes.Conflict);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult<RoleDto>> GetLevelAdminAsync(Guid levelId, CancellationToken cancellationToken = default)
    {
        var role = await Context.Set<Role>()
            .AsNoTracking()
            .Where(r => r.IsBuiltIn && r.AssignableLevelId == levelId)
            // The one owned at System (LevelAdminSeeder); older data may hold per-tenant copies
            .OrderBy(r => r.OwnerScopeId == ScopeIds.System ? 0 : 1)
            .FirstOrDefaultAsync(cancellationToken);

        return role is null
            ? OperationResult<RoleDto>.NotFound("The level's built-in Admin role was not found.")
            : OperationResult<RoleDto>.Ok(AuthRoleMapper.ToDto(role));
    }

    /// <inheritdoc />
    /// <remarks>
    /// A role still referenced by a member's grant, an invitation, a join link or a tenant's default
    /// role cannot be deleted (the foreign keys restrict it). That rejection is returned as 409
    /// <c>CONFLICT</c> instead of an exception, so the role service can report it (GU-95).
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
            foreach (var entry in Context.ChangeTracker.Entries<Role>().Where(e => e.Entity.Id == id).ToList())
            {
                DiscardRejectedChanges(entry.Entity);
            }

            return OperationResult.Fail(
                "The role is still in use and cannot be deleted.",
                409,
                ErrorCodes.Conflict);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult<RoleUsageDto>> GetUsageAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        // The tenant-filtered read: a role of another tenant is NotFound
        var role = await GetByIdAsync(roleId, cancellationToken);
        if (!role.Success || role.Data is null)
        {
            return OperationResult<RoleUsageDto>.NotFound("Role not found.");
        }

        // GU-105 G8: a role owned at a scope can be assigned at that scope and below, so its use is
        // counted everywhere, not only in its owner tenant
        var holders = await Context.Set<UserRole>()
            .CountAsync(ur => ur.RoleId == roleId, cancellationToken);
        var pendingInvitations = await Context.Set<Invitation>()
            .CountAsync(i => i.RoleId == roleId
                && (i.Status == InvitationStatus.Pending || i.Status == InvitationStatus.Expired), cancellationToken);
        var activeJoinLinks = await Context.Set<JoinLink>()
            .CountAsync(l => l.RoleId == roleId && l.Status == JoinLinkStatus.Active, cancellationToken);
        var isDefault = await Context.Set<Tenant>()
            .IgnoreQueryFilters()
            .AnyAsync(t => t.DefaultRoleId == roleId, cancellationToken);

        var implicitScopes = await Context.Set<ScopeImplicitRole>()
            .CountAsync(i => i.RoleId == roleId, cancellationToken);
        return OperationResult<RoleUsageDto>.Ok(new RoleUsageDto(holders, pendingInvitations, activeJoinLinks, isDefault, implicitScopes));
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<ScopedRoleDto>>> ListAtAsync(
        ScopeChain chain,
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(filterParams);
        return OperationResult<PaginatedData<ScopedRoleDto>>.Ok(await ListAtCoreAsync(chain, filterParams, onlyRoleId: null, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<OperationResult<ScopedRoleDto>> GetAtAsync(
        Guid roleId,
        ScopeChain chain,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);

        // The list's row for this role, so the counts and owner fields are computed one way
        var page = await ListAtCoreAsync(chain, new FilterParams { PageSize = 1 }, roleId, cancellationToken);
        return page.Items.SingleOrDefault() is { } row
            ? OperationResult<ScopedRoleDto>.Ok(row)
            : OperationResult<ScopedRoleDto>.NotFound("Role not found.");
    }

    private async Task<PaginatedData<ScopedRoleDto>> ListAtCoreAsync(
        ScopeChain chain,
        FilterParams filterParams,
        Guid? onlyRoleId,
        CancellationToken cancellationToken)
    {
        var scope = chain.Scope.Scope;
        var levelId = scope.LevelId;
        var scopeId = scope.ScopeId;
        var levelKeys = await Levels.KeysAsync(cancellationToken);
        var levelIdsByKey = levelKeys.ToDictionary(kv => kv.Value, kv => kv.Key, StringComparer.Ordinal);
        var tenants = Context.Set<Tenant>();
        var rolePolicies = Context.Set<RolePolicy>();
        var memberships = Context.Set<Membership>();
        var userRoles = Context.Set<UserRole>();
        var options = new ListQueryOptions<Role>
        {
            Fields = new ListFieldMap<Role>()
                .Sort("name", r => r.Name)
                .SortAndFilter("roleType", r => r.RoleType)
                .Sort("policyCount", r => rolePolicies.Count(rp => rp.RoleId == r.Id))
                .Sort("activeMemberCount", MemberCountAt(MembershipStatus.Active, scope))
                .Sort("pendingMemberCount", MemberCountAt(MembershipStatus.Pending, scope))
                .Filter("isSystem", r => r.IsBuiltIn)
                .Filter("ownerLevel", r => r.OwnerLevelId)
                .Filter("assignableLevel", r => r.AssignableLevelId)
                .Search(r => r.Name, r => r.Description),
            DefaultOrder = q => q.OrderBy(r => r.Name),
            TieBreaker = r => r.Id
        };

        // ownerLevel and assignableLevel are filtered by level key; the columns hold level ids
        filterParams = WithLevelIds(filterParams, levelIdsByKey, "ownerLevel", "assignableLevel");

        var visible = DbSet.AsNoTracking().Where(ScopedQueries.RolesVisibleAt(chain));
        if (onlyRoleId is { } id)
        {
            visible = visible.Where(r => r.Id == id);
        }

        var page = await visible
            .ToPagedListAsync(
                filterParams,
                r => new
                {
                    r.Id,
                    r.Name,
                    r.Description,
                    r.RoleType,
                    r.IsBuiltIn,
                    r.AssignableLevelId,
                    r.OwnerScopeId,
                    IsDefault = tenants.Where(t => t.Id == scopeId).Select(t => t.DefaultRoleId).FirstOrDefault() == r.Id,
                    PolicyCount = rolePolicies.Count(rp => rp.RoleId == r.Id),
                    Active = memberships.Count(m => m.LevelId == levelId && m.ScopeId == scopeId && m.Status == MembershipStatus.Active
                        && userRoles.Any(ur => ur.UserId == m.UserId && ur.LevelId == levelId && ur.ScopeId == scopeId && ur.RoleId == r.Id)),
                    Pending = memberships.Count(m => m.LevelId == levelId && m.ScopeId == scopeId && m.Status == MembershipStatus.Pending
                        && userRoles.Any(ur => ur.UserId == m.UserId && ur.LevelId == levelId && ur.ScopeId == scopeId && ur.RoleId == r.Id))
                },
                options,
                cancellationToken);

        var owners = chain.Nodes.ToDictionary(n => n.Scope.ScopeId);
        return new PaginatedData<ScopedRoleDto>
        {
            Items = page.Items.Select(r =>
            {
                var owner = owners[r.OwnerScopeId];
                return new ScopedRoleDto(
                    r.Id, r.Name, r.Description, r.RoleType, r.IsBuiltIn,
                    levelKeys.GetValueOrDefault(r.AssignableLevelId, string.Empty),
                    owner.LevelKey, owner.Scope.ScopeId, owner.Name,
                    IsInherited: r.OwnerScopeId != scopeId,
                    r.IsDefault, r.PolicyCount, r.Active, r.Pending);
            }).ToList(),
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalRecords = page.TotalRecords
        };
    }

    /// <summary>
    /// The people holding the role at <paramref name="scope"/> (any source) whose membership there has
    /// <paramref name="status"/>. Memberships are unique per user and scope, so each person counts once.
    /// </summary>
    private Expression<Func<Role, int>> MemberCountAt(MembershipStatus status, ScopeRef scope)
    {
        var levelId = scope.LevelId;
        var scopeId = scope.ScopeId;
        var memberships = Context.Set<Membership>();
        var userRoles = Context.Set<UserRole>();
        return r => memberships.Count(m => m.LevelId == levelId && m.ScopeId == scopeId && m.Status == status
            && userRoles.Any(ur => ur.UserId == m.UserId && ur.LevelId == levelId && ur.ScopeId == scopeId && ur.RoleId == r.Id));
    }

    /// <summary>Replaces level keys with level ids in the named exact-match filters (unknown keys match nothing).</summary>
    private static FilterParams WithLevelIds(FilterParams filterParams, IReadOnlyDictionary<string, Guid> levelIdsByKey, params string[] names)
    {
        if (!names.Any(filterParams.Filters.ContainsKey))
        {
            return filterParams;
        }

        var filters = new Dictionary<string, string>(filterParams.Filters);
        foreach (var name in names)
        {
            if (filters.TryGetValue(name, out var key))
            {
                filters[name] = (levelIdsByKey.TryGetValue(key, out var id) ? id : Guid.Empty).ToString();
            }
        }

        return filterParams with { Filters = filters };
    }

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: reads by role id without the current tenant filter, because role grants are
    /// checked in sign-in callbacks too. The caller has already checked the role's tenant.
    /// </remarks>
    public async Task<OperationResult<List<RoleGrantDto>>> GetPermissionGrantsAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var grants = await Context.Set<RolePolicy>().AsNoTracking()
            .Where(rp => rp.RoleId == roleId)
            .SelectMany(rp => rp.Policy.PolicyPermissions.Select(pp => new
            {
                pp.Permission.Key,
                rp.PolicyId,
                PolicyName = rp.Policy.Name,
                pp.Effect
            }))
            .OrderBy(g => g.Key)
            .ThenBy(g => g.PolicyName)
            .ToListAsync(cancellationToken);

        return OperationResult<List<RoleGrantDto>>.Ok(
            grants.Select(g => new RoleGrantDto(g.Key, g.PolicyId, g.PolicyName, g.Effect)).ToList());
    }

    private static RolePolicyDto ToLinkDto(RolePolicy link) => new(link.Id, link.RoleId, link.PolicyId);
}
