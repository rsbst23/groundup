using System.Linq.Expressions;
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
    /// SYSTEM BYPASS: Queries the DbContext directly with an explicit tenant filter,
    /// bypassing the tenant-scoped DbSet. Returns the users who hold the Tenant Admin
    /// role in the specified tenant AND have an Active membership there, used by
    /// the last-admin guard. Departed and pending admins do not count. One entry per user.
    /// </remarks>
    public async Task<OperationResult<List<UserRoleDto>>> GetTenantAdminHoldersAsync(
        Guid tenantId,
        CancellationToken cancellationToken = default)
    {
        // The built-in Tenant Admin, found by flag and level: a tenant's own role with the same name is
        // an ordinary role (GU-105)
        var tenantLevelId = await Levels.TenantLevelIdAsync(cancellationToken);
        var dtos = await HeldThroughActiveMembership(Context.Set<UserRole>().AsNoTracking())
            .Where(ur => ur.ScopeId == tenantId
                && ur.Role.IsBuiltIn
                && ur.Role.AssignableLevelId == tenantLevelId)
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
        => await AddAtAsync(
            assignment,
            new ScopeRef(await Levels.LevelIdForAsync(assignment.TenantId, cancellationToken), assignment.TenantId),
            cancellationToken);

    /// <inheritdoc />
    /// <remarks>SYSTEM BYPASS: writes at the scope given, not the current tenant context.</remarks>
    public async Task<OperationResult<UserRoleDto>> AddAtAsync(
        UserRoleDto assignment,
        ScopeRef scope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(assignment);
        var entity = new UserRole
        {
            UserId = assignment.UserId,
            RoleId = assignment.RoleId,
            LevelId = scope.LevelId,
            ScopeId = scope.ScopeId,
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
    public Task<OperationResult<List<ScopedGrantDto>>> GetScopedGrantsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> scopeIds,
        CancellationToken cancellationToken = default)
        => GetScopedGrantsAsync(userId, scopeIds, [], cancellationToken);

    /// <inheritdoc />
    /// <remarks>
    /// SYSTEM BYPASS: the explicit rows and the implicit rows (GU-116) as one <c>UNION ALL</c>, each
    /// joined to the role's policies and permissions in the same way. An implicit row is kept when its
    /// scope is a candidate, its parent is the candidate's parent and the user qualifies there; the
    /// predicates are OR-ed per candidate (a chain has a few).
    /// </remarks>
    public async Task<OperationResult<List<ScopedGrantDto>>> GetScopedGrantsAsync(
        Guid userId,
        IReadOnlyCollection<Guid> scopeIds,
        IReadOnlyCollection<ImplicitGrantCandidate> implicitCandidates,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(scopeIds);
        ArgumentNullException.ThrowIfNull(implicitCandidates);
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
        var held = ScopedQueries.HeldThroughActiveMembership(Context.Set<UserRole>().AsNoTracking(), Context.Set<Membership>());
        var deletedTenants = Context.Set<Tenant>().IgnoreQueryFilters().Where(t => t.IsDeleted);

        var explicitRows =
            from ur in held
            where ur.UserId == userId && ids.Contains(ur.ScopeId)
                // A deleted tenant stays in its children's chains, but its assignments no longer count
                && !deletedTenants.Any(t => t.Id == ur.ScopeId)
            join role in Context.Set<Role>() on ur.RoleId equals role.Id
            join rp in rolePolicies on role.Id equals rp.RoleId into rps
            from rp in rps.DefaultIfEmpty()
            join pp in policyPermissions on rp.PolicyId equals pp.PolicyId into pps
            from pp in pps.DefaultIfEmpty()
            select new GrantRow
            {
                LevelId = ur.LevelId,
                ScopeId = ur.ScopeId,
                RoleId = role.Id,
                RoleName = role.Name,
                IsBuiltIn = role.IsBuiltIn,
                AssignableLevelId = role.AssignableLevelId,
                PolicyId = (Guid?)rp.PolicyId,
                PolicyName = rp.Name,
                Key = pp.Key,
                Effect = (PermissionEffect?)pp.Effect,
                ImplicitFromScopeId = null
            };

        var query = explicitRows;
        if (QualifiedImplicitRoles(userId, implicitCandidates, held) is { } qualified)
        {
            var implicitRows =
                from im in Context.Set<ScopeImplicitRole>().AsNoTracking().Where(qualified)
                where !deletedTenants.Any(t => t.Id == im.ScopeId || t.Id == im.ParentScopeId)
                join role in Context.Set<Role>() on im.RoleId equals role.Id
                join rp in rolePolicies on role.Id equals rp.RoleId into rps
                from rp in rps.DefaultIfEmpty()
                join pp in policyPermissions on rp.PolicyId equals pp.PolicyId into pps
                from pp in pps.DefaultIfEmpty()
                select new GrantRow
                {
                    LevelId = im.LevelId,
                    ScopeId = im.ScopeId,
                    RoleId = role.Id,
                    RoleName = role.Name,
                    IsBuiltIn = role.IsBuiltIn,
                    AssignableLevelId = role.AssignableLevelId,
                    PolicyId = (Guid?)rp.PolicyId,
                    PolicyName = rp.Name,
                    Key = pp.Key,
                    Effect = (PermissionEffect?)pp.Effect,
                    ImplicitFromScopeId = (Guid?)im.ParentScopeId
                };
            query = query.Concat(implicitRows);
        }

        var rows = await query.Distinct().ToListAsync(cancellationToken);
        return OperationResult<List<ScopedGrantDto>>.Ok(rows
            .Select(r => new ScopedGrantDto(
                r.LevelId, r.ScopeId, r.RoleId, r.RoleName, r.IsBuiltIn, r.AssignableLevelId, r.PolicyId, r.PolicyName, r.Key, r.Effect,
                r.ImplicitFromScopeId))
            .ToList());
    }

    /// <summary>
    /// The implicit roles the user holds among the candidates, as one predicate: per candidate, the row
    /// at the candidate's scope under the candidate's parent, where the user has an Active membership at
    /// the parent or an assignment held at one of the parent's counted scopes. Null without candidates.
    /// </summary>
    private Expression<Func<ScopeImplicitRole, bool>>? QualifiedImplicitRoles(
        Guid userId, IReadOnlyCollection<ImplicitGrantCandidate> candidates, IQueryable<UserRole> held)
    {
        var memberships = Context.Set<Membership>();
        Expression<Func<ScopeImplicitRole, bool>>? predicate = null;
        foreach (var candidate in candidates)
        {
            var scopeId = candidate.ScopeId;
            var parentId = candidate.ParentScopeId;
            var parentCounted = candidate.ParentCountedScopeIds.Distinct().ToList();
            Expression<Func<ScopeImplicitRole, bool>> one = im =>
                im.ScopeId == scopeId
                && im.ParentScopeId == parentId
                && (memberships.Any(m => m.UserId == userId && m.ScopeId == parentId && m.Status == MembershipStatus.Active)
                    || held.Any(ur => ur.UserId == userId && parentCounted.Contains(ur.ScopeId)));
            predicate = predicate is null ? one : OrElse(predicate, one);
        }

        return predicate;
    }

    private static Expression<Func<T, bool>> OrElse<T>(Expression<Func<T, bool>> left, Expression<Func<T, bool>> right)
    {
        var parameter = left.Parameters[0];
        var rightBody = new ParameterReplacer(right.Parameters[0], parameter).Visit(right.Body);
        return Expression.Lambda<Func<T, bool>>(Expression.OrElse(left.Body, rightBody), parameter);
    }

    /// <summary>Replaces one lambda parameter with another, so two predicates share it.</summary>
    private sealed class ParameterReplacer(ParameterExpression from, ParameterExpression to) : ExpressionVisitor
    {
        protected override Expression VisitParameter(ParameterExpression node) => node == from ? to : base.VisitParameter(node);
    }

    /// <summary>One grant row of the union; a named type so both parts have the same shape.</summary>
    private sealed class GrantRow
    {
        public Guid LevelId { get; init; }
        public Guid ScopeId { get; init; }
        public Guid RoleId { get; init; }
        public string RoleName { get; init; } = string.Empty;
        public bool IsBuiltIn { get; init; }
        public Guid AssignableLevelId { get; init; }
        public Guid? PolicyId { get; init; }
        public string? PolicyName { get; init; }
        public string? Key { get; init; }
        public PermissionEffect? Effect { get; init; }
        public Guid? ImplicitFromScopeId { get; init; }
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
