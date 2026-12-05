using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Repositories.Mappers;
using GroundUp.Auth.Repositories.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Repositories;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Repositories;

/// <summary>
/// Repository implementation for UserRole rows (assignments at a scope, GU-105), limited to the
/// current tenant's assignments, and provides a method for querying all role assignments for a
/// user within the current tenant. Until GU-105 task 6, <see cref="UserRoleDto.TenantId"/> is the
/// assignment's scope: a tenant, or <c>ScopeIds.System</c> for the SuperAdmin.
/// <para>
/// The lookups below feed permission checks and token claims, so they return only roles held
/// through an <see cref="MembershipStatus.Active"/> membership: a pending member's roles are
/// stored but have no effect. A user can hold one role from several sources (one row each);
/// the lookups return each role once.
/// </para>
/// </summary>
public sealed class UserRoleRepository : TenantScopedRepository<UserRole, UserRoleDto>, IUserRoleRepository
{
    private static readonly string[] KeptOnUpdate = [nameof(UserRole.LevelId), nameof(UserRole.ScopeId)];

    /// <summary>
    /// Initializes a new instance of <see cref="UserRoleRepository"/>.
    /// </summary>
    /// <param name="context">The EF Core database context.</param>
    /// <param name="tenantContext">Provides the current tenant identity for automatic filtering.</param>
    /// <param name="levels">The System and Tenant level ids.</param>
    public UserRoleRepository(DbContext context, ITenantContext tenantContext, AuthScopeLevels levels)
        : base(context, tenantContext, levels, AuthUserRoleMapper.ToDto, AuthUserRoleMapper.ToEntity)
    {
    }

    /// <inheritdoc />
    protected override IReadOnlyList<string> ScopeProperties => KeptOnUpdate;

    /// <inheritdoc />
    protected override System.Linq.Expressions.Expression<Func<UserRole, bool>> TenantFilter(Guid tenantId, Guid tenantLevelId)
        => ur => ur.ScopeId == tenantId;

    /// <inheritdoc />
    protected override void StampScope(UserRole entity, Guid tenantId, Guid tenantLevelId)
    {
        entity.LevelId = tenantLevelId;
        entity.ScopeId = tenantId;
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<UserRoleDto>>> GetByUserIdAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var tenantId = TenantContext.TenantId;

        var entities = await HeldThroughActiveMembership(DbSet.AsNoTracking())
            .Where(ur => ur.UserId == userId && ur.ScopeId == tenantId)
            .ToListAsync(cancellationToken);

        var dtos = entities.Select(AuthUserRoleMapper.ToDto).DistinctBy(r => r.RoleId).ToList();
        return OperationResult<List<UserRoleDto>>.Ok(dtos);
    }

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: Queries the DbContext directly with an explicit tenant filter,
    /// bypassing the tenant-scoped DbSet. Includes the Role navigation property to
    /// populate RoleName in the DTO projection.
    /// </remarks>
    public async Task<OperationResult<List<UserRoleDto>>> GetByUserIdForTenantAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var dtos = await HeldThroughActiveMembership(Context.Set<UserRole>().AsNoTracking())
            .Where(ur => ur.UserId == userId && ur.ScopeId == tenantId)
            .Select(ur => new UserRoleDto(ur.Id, ur.UserId, ur.RoleId, ur.ScopeId, ur.Role.Name, ur.Source))
            .ToListAsync(cancellationToken);

        return OperationResult<List<UserRoleDto>>.Ok(dtos.DistinctBy(r => r.RoleId).ToList());
    }

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: This method intentionally queries the DbContext directly,
    /// bypassing the tenant-filtered DbSet. This is required for resolving system-level
    /// roles that transcend tenant boundaries. Includes the Role navigation property
    /// to populate RoleName in the DTO projection. System roles are assigned at the System scope,
    /// where the SuperAdmin bootstrap creates an Active membership.
    /// </remarks>
    public async Task<OperationResult<List<UserRoleDto>>> GetSystemRolesForUserAsync(
        Guid userId,
        CancellationToken cancellationToken = default)
    {
        var dtos = await HeldThroughActiveMembership(Context.Set<UserRole>().AsNoTracking())
            .Where(ur => ur.UserId == userId && ur.Role.RoleType == RoleType.System)
            .Select(ur => new UserRoleDto(ur.Id, ur.UserId, ur.RoleId, ur.ScopeId, ur.Role.Name, ur.Source))
            .ToListAsync(cancellationToken);

        return OperationResult<List<UserRoleDto>>.Ok(dtos.DistinctBy(r => r.RoleId).ToList());
    }

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: queries the DbContext directly for the given tenants. One query with left
    /// joins (role → its policies in the same tenant → their permissions). The tenant check goes
    /// through the soft-delete filter on <see cref="Tenant"/>, so a deleted tenant's grants are left out.
    /// </remarks>
    public async Task<OperationResult<List<PermissionGrantDto>>> GetGrantsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> tenantIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenantIds);
        var ids = tenantIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return OperationResult<List<PermissionGrantDto>>.Ok([]);
        }

        var tenants = Context.Set<Tenant>();
        var rolePolicies =
            from link in Context.Set<RolePolicy>()
            join policy in Context.Set<Policy>() on link.PolicyId equals policy.Id
            select new { link.RoleId, ScopeId = policy.OwnerScopeId, PolicyId = policy.Id, policy.Name };
        var policyPermissions =
            from link in Context.Set<PolicyPermission>()
            join permission in Context.Set<Permission>() on link.PermissionId equals permission.Id
            select new { link.PolicyId, permission.Key, link.Effect };

        var rows = await (
                from ur in HeldThroughActiveMembership(Context.Set<UserRole>().AsNoTracking())
                where ur.UserId == userId
                    && ids.Contains(ur.ScopeId)
                    && tenants.Any(t => t.Id == ur.ScopeId)
                join role in Context.Set<Role>() on ur.RoleId equals role.Id
                // The role is owned at the assignment's tenant, or is a built-in Admin (owned at System)
                where role.OwnerScopeId == ur.ScopeId || role.IsBuiltIn
                join rp in rolePolicies
                    on new { RoleId = role.Id, ur.ScopeId } equals new { rp.RoleId, rp.ScopeId } into rps
                from rp in rps.DefaultIfEmpty()
                join pp in policyPermissions on rp.PolicyId equals pp.PolicyId into pps
                from pp in pps.DefaultIfEmpty()
                select new
                {
                    ur.ScopeId,
                    RoleId = role.Id,
                    RoleName = role.Name,
                    PolicyId = (Guid?)rp.PolicyId,
                    PolicyName = rp.Name,
                    Key = pp.Key,
                    Effect = (PermissionEffect?)pp.Effect
                })
            .Distinct()
            .ToListAsync(cancellationToken);

        return OperationResult<List<PermissionGrantDto>>.Ok(rows
            .Select(r => new PermissionGrantDto(r.ScopeId, r.RoleId, r.RoleName, r.PolicyId, r.PolicyName, r.Key, r.Effect))
            .ToList());
    }

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: Queries the DbContext directly with an explicit tenant filter,
    /// bypassing the tenant-scoped DbSet. Returns the users who hold the TenantAdmin
    /// role in the specified tenant AND have an Active membership there, used by
    /// the last-admin guard. Departed and pending admins do not count. One entry per user.
    /// </remarks>
    public async Task<OperationResult<List<UserRoleDto>>> GetTenantAdminHoldersAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var dtos = await HeldThroughActiveMembership(Context.Set<UserRole>().AsNoTracking())
            .Where(ur => ur.ScopeId == tenantId
                && ur.Role.Name == Auth.Core.AuthRoleNames.TenantAdmin)
            .Select(ur => new UserRoleDto(ur.Id, ur.UserId, ur.RoleId, ur.ScopeId, ur.Role.Name, ur.Source))
            .ToListAsync(cancellationToken);

        return OperationResult<List<UserRoleDto>>.Ok(dtos.DistinctBy(r => r.UserId).ToList());
    }

    /// <inheritdoc />
    /// <remarks>SYSTEM BYPASS: queries the DbContext directly; the role names its own tenant.</remarks>
    public async Task<OperationResult<List<Guid>>> GetActiveHolderIdsAsync(
        Guid roleId,
        CancellationToken cancellationToken = default)
    {
        var userIds = await HeldThroughActiveMembership(Context.Set<UserRole>().AsNoTracking())
            .Where(ur => ur.RoleId == roleId)
            .Select(ur => ur.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return OperationResult<List<Guid>>.Ok(userIds);
    }

    /// <inheritdoc />
    /// <remarks>SYSTEM BYPASS: targets <paramref name="tenantId"/> explicitly.</remarks>
    public async Task<OperationResult<List<UserRoleDto>>> GetAssignmentsAsync(
        Guid userId,
        Guid roleId,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var dtos = await Context.Set<UserRole>()
            .AsNoTracking()
            .Where(ur => ur.UserId == userId && ur.RoleId == roleId && ur.ScopeId == tenantId)
            .Select(ur => new UserRoleDto(ur.Id, ur.UserId, ur.RoleId, ur.ScopeId, ur.Role.Name, ur.Source))
            .ToListAsync(cancellationToken);

        return OperationResult<List<UserRoleDto>>.Ok(dtos);
    }

    /// <inheritdoc />
    /// <remarks>SYSTEM BYPASS: targets <paramref name="tenantId"/> explicitly.</remarks>
    public async Task<OperationResult<List<UserRoleDto>>> GetAllForTenantAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        var dtos = await Context.Set<UserRole>()
            .AsNoTracking()
            .Where(ur => ur.UserId == userId && ur.ScopeId == tenantId)
            .Select(ur => new UserRoleDto(ur.Id, ur.UserId, ur.RoleId, ur.ScopeId, ur.Role.Name, ur.Source))
            .ToListAsync(cancellationToken);

        return OperationResult<List<UserRoleDto>>.Ok(dtos);
    }

    /// <inheritdoc />
    /// <remarks>SYSTEM BYPASS: keeps the assignment's own tenant instead of the current tenant context.</remarks>
    public async Task<OperationResult<UserRoleDto>> AddForTenantAsync(
        UserRoleDto assignment,
        CancellationToken cancellationToken = default)
    {
        var entity = new UserRole
        {
            UserId = assignment.UserId,
            RoleId = assignment.RoleId,
            LevelId = await Levels.LevelIdForAsync(assignment.TenantId, cancellationToken),
            ScopeId = assignment.TenantId,
            Source = assignment.Source
        };
        Context.Set<UserRole>().Add(entity);

        try
        {
            await Context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // Restore the context so a retry on it is not poisoned. The expected cause is a concurrent
            // insert of the same role and source; the caller re-reads.
            Context.Entry(entity).State = EntityState.Detached;
            return OperationResult<UserRoleDto>.Fail(
                "The role assignment already exists.", 409, GroundUp.Core.ErrorCodes.Conflict);
        }

        return OperationResult<UserRoleDto>.Ok(
            new UserRoleDto(entity.Id, entity.UserId, entity.RoleId, entity.ScopeId, assignment.RoleName, entity.Source),
            statusCode: 201);
    }

    /// <inheritdoc />
    /// <remarks>SYSTEM BYPASS: targets <paramref name="tenantId"/> explicitly.</remarks>
    public async Task<OperationResult<List<UserRoleDto>>> RemoveAssignmentsAsync(
        Guid userId,
        Guid? roleId,
        Guid tenantId,
        RoleAssignmentSource? source,
        CancellationToken cancellationToken = default)
    {
        var query = Context.Set<UserRole>()
            .Include(ur => ur.Role)
            .Where(ur => ur.UserId == userId && ur.ScopeId == tenantId);
        if (roleId is not null)
        {
            query = query.Where(ur => ur.RoleId == roleId.Value);
        }

        if (source is not null)
        {
            query = query.Where(ur => ur.Source == source.Value);
        }

        var entities = await query.ToListAsync(cancellationToken);
        if (entities.Count == 0)
        {
            return OperationResult<List<UserRoleDto>>.Ok([]);
        }

        var removed = entities
            .Select(ur => new UserRoleDto(ur.Id, ur.UserId, ur.RoleId, ur.ScopeId, ur.Role.Name, ur.Source))
            .ToList();
        Context.Set<UserRole>().RemoveRange(entities);

        try
        {
            await Context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            foreach (var entity in entities)
            {
                Context.Entry(entity).State = EntityState.Unchanged;
            }

            return OperationResult<List<UserRoleDto>>.Fail(
                "A conflict occurred while removing the role.", 409, GroundUp.Core.ErrorCodes.Conflict);
        }

        return OperationResult<List<UserRoleDto>>.Ok(removed);
    }

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: one query with left joins (assignment → role → its policies → their permissions),
    /// for assignments at the given scopes held through an Active membership at the same scope. The
    /// role and policy owners are not checked: the grant rules allow only roles owned at the
    /// assignment's scope or above (GU-105 tasks 7 and 9).
    /// </remarks>
    public async Task<OperationResult<List<ScopedGrantDto>>> GetScopedGrantsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> scopeIds,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scopeIds);
        var ids = scopeIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return OperationResult<List<ScopedGrantDto>>.Ok([]);
        }

        var rolePolicies =
            from link in Context.Set<RolePolicy>()
            join policy in Context.Set<Policy>() on link.PolicyId equals policy.Id
            select new { link.RoleId, PolicyId = policy.Id, policy.Name };
        var policyPermissions =
            from link in Context.Set<PolicyPermission>()
            join permission in Context.Set<Permission>() on link.PermissionId equals permission.Id
            select new { link.PolicyId, permission.Key, link.Effect };

        var rows = await (
                from ur in ScopedQueries.HeldThroughActiveMembership(Context.Set<UserRole>().AsNoTracking(), Context.Set<Membership>())
                where ur.UserId == userId && ids.Contains(ur.ScopeId)
                join role in Context.Set<Role>() on ur.RoleId equals role.Id
                join rp in rolePolicies on role.Id equals rp.RoleId into rps
                from rp in rps.DefaultIfEmpty()
                join pp in policyPermissions on rp.PolicyId equals pp.PolicyId into pps
                from pp in pps.DefaultIfEmpty()
                select new
                {
                    ur.LevelId,
                    ur.ScopeId,
                    RoleId = role.Id,
                    RoleName = role.Name,
                    role.IsBuiltIn,
                    role.AssignableLevelId,
                    PolicyId = (Guid?)rp.PolicyId,
                    PolicyName = rp.Name,
                    Key = pp.Key,
                    Effect = (PermissionEffect?)pp.Effect
                })
            .Distinct()
            .ToListAsync(cancellationToken);

        return OperationResult<List<ScopedGrantDto>>.Ok(rows
            .Select(r => new ScopedGrantDto(
                r.LevelId, r.ScopeId, r.RoleId, r.RoleName, r.IsBuiltIn, r.AssignableLevelId, r.PolicyId, r.PolicyName, r.Key, r.Effect))
            .ToList());
    }

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: one query. The System level's built-in Admin (owned at System and assignable
    /// there), assigned at the System scope through an Active System membership.
    /// </remarks>
    public async Task<bool> IsSystemAdminAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var systemLevelId = await Levels.SystemLevelIdAsync(cancellationToken);
        var systemScope = ScopeIds.System;
        return await ScopedQueries.HeldThroughActiveMembership(Context.Set<UserRole>().AsNoTracking(), Context.Set<Membership>())
            .AnyAsync(ur => ur.UserId == userId
                && ur.LevelId == systemLevelId
                && ur.ScopeId == systemScope
                && ur.Role.IsBuiltIn
                && ur.Role.OwnerScopeId == systemScope
                && ur.Role.AssignableLevelId == systemLevelId,
                cancellationToken);
    }

    /// <inheritdoc />
    /// <remarks>SYSTEM BYPASS: targets <paramref name="scope"/> explicitly (GU-105 G9).</remarks>
    public async Task<OperationResult<List<Guid>>> GetHolderIdsAtAsync(
        Guid roleId,
        ScopeRef scope,
        CancellationToken cancellationToken = default)
    {
        var levelId = scope.LevelId;
        var scopeId = scope.ScopeId;
        var userIds = await ScopedQueries.HeldThroughActiveMembership(Context.Set<UserRole>().AsNoTracking(), Context.Set<Membership>())
            .Where(ur => ur.RoleId == roleId && ur.LevelId == levelId && ur.ScopeId == scopeId)
            .Select(ur => ur.UserId)
            .Distinct()
            .ToListAsync(cancellationToken);

        return OperationResult<List<Guid>>.Ok(userIds);
    }

    /// <summary>
    /// Keeps only assignments whose user has an Active membership in the assignment's tenant.
    /// </summary>
    private IQueryable<UserRole> HeldThroughActiveMembership(IQueryable<UserRole> query) =>
        query.Where(ur => Context.Set<Membership>().Any(ut =>
            ut.UserId == ur.UserId
            && ut.ScopeId == ur.ScopeId
            && ut.Status == MembershipStatus.Active));
}
