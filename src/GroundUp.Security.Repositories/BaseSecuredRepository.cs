using System.Linq.Expressions;
using System.Reflection;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Entities;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Security;
using GroundUp.Repositories;
using GroundUp.Security.Core.Configuration;
using GroundUp.Security.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Security.Repositories;

/// <summary>
/// A tenant repository whose records are also filtered by object-level grants (GU-40, Requirement 7, design E7, E8,
/// P2). Every read keeps only the records the person may read, inside the database query, after the tenant filter
/// and before a derived class's query hook (which cannot remove it). A record the person may not read is not found
/// (D10). Update and delete need the type's update or delete permission on the record; putting a record into a
/// container (create, or a move) needs the create or update permission on that container too, and the container
/// must be in the record's scope (G1).
/// <para>Lists of container-secured types use Two-step (the items the person may see, then <c>key = ANY</c>); types
/// with single-record grants, single records and set-based checks use Exists. Inside
/// <see cref="IRecordAccessScope.AsSystem"/> nothing is filtered.</para>
/// <para>A list should name its scopes (<see cref="GetAllInScopesAsync"/>); without them the scopes are first read
/// from the matching records, one more query.</para>
/// </summary>
/// <typeparam name="TEntity">The secured entity, named with <c>Secure&lt;TEntity&gt;</c> at setup.</typeparam>
/// <typeparam name="TDto">The DTO.</typeparam>
public abstract class BaseSecuredRepository<TEntity, TDto> : BaseTenantRepository<TEntity, TDto>
    where TEntity : BaseEntity, ITenantEntity
    where TDto : class
{
    private static readonly MethodInfo ContainerInScopeMethod = typeof(BaseSecuredRepository<TEntity, TDto>)
        .GetMethod(nameof(ContainerInScopeCoreAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly RecordSecurity _security;

    /// <summary>Initializes a new instance of the <see cref="BaseSecuredRepository{TEntity, TDto}"/> class.</summary>
    protected BaseSecuredRepository(
        DbContext context,
        ITenantContext tenantContext,
        Func<TEntity, TDto> mapToDto,
        Func<TDto, TEntity> mapToEntity,
        RecordSecurity security)
        : base(context, tenantContext, mapToDto, mapToEntity)
    {
        _security = security ?? throw new ArgumentNullException(nameof(security));
        Secured = security.Options.Secured<TEntity>();
    }

    /// <summary>The secured type, as named at setup.</summary>
    protected SecuredType<TEntity> Secured { get; }

    /// <summary>The context's effective grants.</summary>
    protected IQueryable<EffectiveGrant> EffectiveGrants => Context.Set<EffectiveGrant>().AsNoTracking();

    #region Lists

    /// <summary>A page of the readable records; the scopes are read from the matching records first.</summary>
    protected override async Task<OperationResult<PaginatedData<TDto>>> GetAllAsync(
        FilterParams filterParams,
        Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper,
        CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<PaginatedData<TDto>>();

        var scopes = await ScopesOfAsync(queryShaper, cancellationToken);
        return await GetAllInScopesAsync(filterParams, scopes, queryShaper, cancellationToken);
    }

    /// <summary>A projected page of the readable records; the scopes are read from the matching records first.</summary>
    protected override async Task<OperationResult<PaginatedData<TResult>>> GetAllAsync<TResult>(
        FilterParams filterParams,
        Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper,
        Expression<Func<TEntity, TResult>> projection,
        ListQueryOptions<TEntity>? options = null,
        CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<PaginatedData<TResult>>();

        var scopes = await ScopesOfAsync(queryShaper, cancellationToken);
        return await GetAllInScopesAsync(filterParams, scopes, queryShaper, projection, options, cancellationToken);
    }

    /// <summary>A page of the readable records of <paramref name="scopeIds"/> (records of other scopes are left out).</summary>
    protected async Task<OperationResult<PaginatedData<TDto>>> GetAllInScopesAsync(
        FilterParams filterParams,
        IReadOnlyCollection<Guid> scopeIds,
        Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper,
        CancellationToken cancellationToken = default)
    {
        var filter = await AccessFilterAsync(Secured.Permissions.Read, scopeIds, singleRecords: false, cancellationToken);
        return await base.GetAllAsync(filterParams, q => Shape(queryShaper, q).Where(filter), cancellationToken);
    }

    /// <summary>A projected page of the readable records of <paramref name="scopeIds"/>.</summary>
    protected async Task<OperationResult<PaginatedData<TResult>>> GetAllInScopesAsync<TResult>(
        FilterParams filterParams,
        IReadOnlyCollection<Guid> scopeIds,
        Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper,
        Expression<Func<TEntity, TResult>> projection,
        ListQueryOptions<TEntity>? options = null,
        CancellationToken cancellationToken = default)
    {
        var filter = await AccessFilterAsync(Secured.Permissions.Read, scopeIds, singleRecords: false, cancellationToken);
        return await base.GetAllAsync(filterParams, q => Shape(queryShaper, q).Where(filter), projection, options, cancellationToken);
    }

    #endregion

    #region Single records

    /// <summary>The record, or not found when it does not exist or the person may not read it.</summary>
    protected override async Task<OperationResult<TDto>> GetByIdAsync(
        Guid id,
        Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper,
        CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<TDto>();

        var place = await PlaceOfAsync(id, cancellationToken);
        if (place is null)
            return OperationResult<TDto>.NotFound();

        var filter = await AccessFilterAsync(Secured.Permissions.Read, [place.Scope], singleRecords: true, cancellationToken);
        return await base.GetByIdAsync(id, q => Shape(queryShaper, q).Where(filter), cancellationToken);
    }

    /// <summary>
    /// Adds the record. With an access key, the container must be in the record's scope and the person must be allowed
    /// to create there. A record with single-record grants starts unrestricted.
    /// </summary>
    public override async Task<OperationResult<TDto>> AddAsync(TDto dto, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<TDto>();

        var entity = MapToEntity(dto);
        if (Secured.AccessKeyOf(entity) is Guid target)
        {
            if (Secured.UsesRecordGrants)
                return OperationResult<TDto>.BadRequest("A new record starts unrestricted; restrict it once it exists.");

            var allowed = await CheckContainerAsync(Secured.ScopeOf(entity), target, Secured.Permissions.Create, cancellationToken);
            if (!allowed.Success)
                return allowed.AsFailure<TDto>();
        }

        return await base.AddAsync(dto, cancellationToken);
    }

    /// <summary>
    /// Updates the record: not found if the person may not read it, forbidden if they may not update it. A changed
    /// access key needs the update permission on the new container too; the scope cannot change.
    /// </summary>
    public override async Task<OperationResult<TDto>> UpdateAsync(Guid id, TDto dto, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<TDto>();

        var place = await PlaceOfAsync(id, cancellationToken);
        if (place is null || !await MayAsync(id, place.Scope, Secured.Permissions.Read, cancellationToken))
            return OperationResult<TDto>.NotFound();

        if (!await MayAsync(id, place.Scope, Secured.Permissions.Update, cancellationToken))
            return OperationResult<TDto>.Forbidden("You may not change this record.");

        var incoming = MapToEntity(dto);
        if (Secured.ScopeOf(incoming) != place.Scope)
            return OperationResult<TDto>.BadRequest("A record cannot move to another scope.");

        var key = Secured.AccessKeyOf(incoming);
        if (key != place.Key && key is Guid target)
        {
            var allowed = Secured.UsesRecordGrants
                ? (target == id ? OperationResult.Ok() : OperationResult.BadRequest("A record's access key is its own id or none."))
                : await CheckContainerAsync(place.Scope, target, Secured.Permissions.Update, cancellationToken);
            if (!allowed.Success)
                return allowed.AsFailure<TDto>();
        }

        return await base.UpdateAsync(id, dto, cancellationToken);
    }

    /// <summary>Deletes the record: not found if the person may not read it, forbidden if they may not delete it.</summary>
    public override async Task<OperationResult> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return await base.DeleteAsync(id, cancellationToken);

        var place = await PlaceOfAsync(id, cancellationToken);
        if (place is null || !await MayAsync(id, place.Scope, Secured.Permissions.Read, cancellationToken))
            return OperationResult.NotFound();

        if (!await MayAsync(id, place.Scope, Secured.Permissions.Delete, cancellationToken))
            return OperationResult.Forbidden("You may not delete this record.");

        // The deletion's event is tagged from here once the record is gone (gap Q1)
        _security.RememberDeleted(Secured.ItemType, id, new RecordAccessTag(place.Scope, place.Key));
        return await base.DeleteAsync(id, cancellationToken);
    }

    #endregion

    #region Set-based checks

    /// <summary>
    /// The records among <paramref name="ids"/> the person may <paramref name="permissionKey"/> (an app's own action,
    /// Requirement 8): the feature at their scope and the grants, in one query. Unknown ids and other tenants' are left out.
    /// </summary>
    public async Task<OperationResult<IReadOnlyList<Guid>>> AllowedAsync(
        string permissionKey, IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionKey);
        ArgumentNullException.ThrowIfNull(ids);
        if (!HasTenant)
            return TenantRequired<IReadOnlyList<Guid>>();

        var wanted = ids.Distinct().ToArray();
        var tenantId = TenantContext.TenantId;
        var records = DbSet.AsNoTracking().Where(e => e.TenantId == tenantId && wanted.Contains(e.Id));
        var scopes = await records.Select(Secured.Scope).Distinct().ToListAsync(cancellationToken);
        var filter = await AccessFilterAsync(permissionKey, scopes, singleRecords: true, cancellationToken);
        var query = records.Where(filter);
        if (permissionKey != Secured.Permissions.Read)
        {
            // What cannot be read cannot be acted on: a Deny of read wins over an Allow of the action
            query = query.Where(await AccessFilterAsync(Secured.Permissions.Read, scopes, singleRecords: true, cancellationToken));
        }

        var allowed = await query.Select(e => e.Id).ToListAsync(cancellationToken);
        return OperationResult<IReadOnlyList<Guid>>.Ok(allowed);
    }

    /// <summary>
    /// The access keys among <paramref name="accessKeys"/> (containers, or records with single-record grants) where the
    /// current person may <paramref name="permissionKey"/> a record of <paramref name="scopeId"/>, and read it: for a
    /// picker of the containers a record may be put in. Whether the keys exist there is not checked.
    /// </summary>
    public async Task<OperationResult<IReadOnlyList<Guid>>> AccessKeysAllowedAsync(
        string permissionKey, Guid scopeId, IReadOnlyCollection<Guid> accessKeys, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionKey);
        ArgumentNullException.ThrowIfNull(accessKeys);
        if (!HasTenant)
            return TenantRequired<IReadOnlyList<Guid>>();

        var places = await PlacesAllowedAsync(null, permissionKey, scopeId, accessKeys.Distinct().ToArray(), cancellationToken);
        return OperationResult<IReadOnlyList<Guid>>.Ok(places.Keys.ToList());
    }

    /// <summary>
    /// The people among <paramref name="userIds"/> who may <paramref name="permissionKey"/> (and read) a record of
    /// <paramref name="scopeId"/> with <paramref name="accessKey"/> (null: a record without one), whether or not it exists
    /// yet: for example an assignee (gap Q3). Each is resolved as that person, also inside system access.
    /// </summary>
    public async Task<OperationResult<IReadOnlyList<Guid>>> PeopleAllowedAsync(
        string permissionKey, Guid scopeId, Guid? accessKey, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionKey);
        ArgumentNullException.ThrowIfNull(userIds);
        if (!HasTenant)
            return TenantRequired<IReadOnlyList<Guid>>();

        Guid[] keys = accessKey is Guid key ? [key] : [];
        var allowed = new List<Guid>();
        foreach (var user in userIds.Where(u => u != Guid.Empty).Distinct())
        {
            var places = await PlacesAllowedAsync(user, permissionKey, scopeId, keys, cancellationToken);
            if (accessKey is null ? places.WithoutKey : places.Keys.Count > 0)
                allowed.Add(user);
        }

        return OperationResult<IReadOnlyList<Guid>>.Ok(allowed);
    }

    /// <summary>
    /// For one person (null: the current one) at one scope: whether a record without a key passes, and which of
    /// <paramref name="keys"/> do, for <paramref name="permissionKey"/> and for read (the same rules as the filter).
    /// </summary>
    private async Task<(bool WithoutKey, HashSet<Guid> Keys)> PlacesAllowedAsync(
        Guid? userId, string permissionKey, Guid scopeId, Guid[] keys, CancellationToken cancellationToken)
    {
        var action = await PlacesAllowedForAsync(userId, permissionKey, scopeId, keys, cancellationToken);
        if (permissionKey == Secured.Permissions.Read || (!action.WithoutKey && action.Keys.Count == 0))
            return action;

        // What cannot be read cannot be acted on
        var read = await PlacesAllowedForAsync(userId, Secured.Permissions.Read, scopeId, action.Keys.ToArray(), cancellationToken);
        return (action.WithoutKey && read.WithoutKey, read.Keys);
    }

    private async Task<(bool WithoutKey, HashSet<Guid> Keys)> PlacesAllowedForAsync(
        Guid? userId, string permissionKey, Guid scopeId, Guid[] keys, CancellationToken cancellationToken)
    {
        var plan = await _security.PlanAsync(Secured, permissionKey, [scopeId], userId, cancellationToken);
        if (plan.IsSystem)
            return (true, keys.ToHashSet());

        var decision = plan.Scopes.SingleOrDefault();
        if (decision is null || !decision.FeatureHeld)
            return (false, []);
        if (decision.Mode == AccessMode.Off)
            return (true, keys.ToHashSet());

        var pairs = plan.PairKeys;
        var allow = plan.AllowingPolicies;
        var deny = plan.DenyingPolicies;
        var denied = keys.Length == 0 || pairs.Length == 0 || deny.Length == 0
            ? []
            : await EffectiveGrants.Where(g => keys.Contains(g.ItemId) && pairs.Contains(g.PairKey) && deny.Contains(g.PolicyId))
                .Select(g => g.ItemId).Distinct().ToListAsync(cancellationToken);
        var allowed = decision.Mode == AccessMode.Implied
            ? keys.ToHashSet()
            : keys.Length == 0 || pairs.Length == 0 || allow.Length == 0
                ? []
                : (await EffectiveGrants.Where(g => keys.Contains(g.ItemId) && pairs.Contains(g.PairKey) && allow.Contains(g.PolicyId))
                    .Select(g => g.ItemId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
        allowed.ExceptWith(denied);
        return (decision.Mode == AccessMode.Implied || !Secured.HideRecordsWithoutKey, allowed);
    }

    #endregion

    #region The filter

    /// <summary>
    /// The filter for <paramref name="permissionKey"/> at <paramref name="scopeIds"/> for the current person. Two-step for
    /// a container-secured list, Exists for single records and for types with single-record grants (P2).
    /// </summary>
    protected async Task<Expression<Func<TEntity, bool>>> AccessFilterAsync(
        string permissionKey, IReadOnlyCollection<Guid> scopeIds, bool singleRecords, CancellationToken cancellationToken = default)
    {
        var plan = await _security.PlanAsync(Secured, permissionKey, scopeIds, cancellationToken: cancellationToken);
        if (!plan.IsSystem && !singleRecords && !Secured.UsesRecordGrants && plan.Scopes.Any(s => s.Mode != AccessMode.Off && s.FeatureHeld))
        {
            plan = await WithItemListsAsync(plan, cancellationToken);
        }

        return RecordAccessFilter.For(Secured, plan, EffectiveGrants);
    }

    private async Task<RecordAccessPlan> WithItemListsAsync(RecordAccessPlan plan, CancellationToken cancellationToken)
    {
        var pairs = plan.PairKeys;
        var allow = plan.AllowingPolicies;
        var deny = plan.DenyingPolicies;
        var denied = pairs.Length == 0 || deny.Length == 0
            ? []
            : await EffectiveGrants.Where(g => pairs.Contains(g.PairKey) && deny.Contains(g.PolicyId))
                .Select(g => g.ItemId).Distinct().ToListAsync(cancellationToken);
        var allowed = pairs.Length == 0 || allow.Length == 0 || plan.Scopes.All(s => s.Mode != AccessMode.Explicit)
            ? []
            : await EffectiveGrants.Where(g => pairs.Contains(g.PairKey) && allow.Contains(g.PolicyId))
                .Select(g => g.ItemId).Distinct().ToListAsync(cancellationToken);
        return plan with
        {
            VisibleItems = allowed.Except(denied).ToArray(),
            DeniedItems = denied.ToArray(),
        };
    }

    /// <summary>Whether the person may <paramref name="permissionKey"/> the record <paramref name="id"/> of <paramref name="scope"/>.</summary>
    private async Task<bool> MayAsync(Guid id, Guid scope, string permissionKey, CancellationToken cancellationToken)
    {
        var filter = await AccessFilterAsync(permissionKey, [scope], singleRecords: true, cancellationToken);
        return await DbSet.AsNoTracking().Where(e => e.Id == id).Where(filter).AnyAsync(cancellationToken);
    }

    /// <summary>
    /// The container exists in the scope, and the person may <paramref name="permissionKey"/> there and read there
    /// (Requirement 7.2, G1): a record is not put where its author could no longer see it. For a derived class's own
    /// insert of a container-secured type; <see cref="AddAsync"/> and <see cref="UpdateAsync"/> call it themselves.
    /// </summary>
    protected async Task<OperationResult> CheckContainerAsync(Guid scope, Guid containerId, string permissionKey, CancellationToken cancellationToken)
    {
        var action = await CheckContainerForAsync(scope, containerId, permissionKey, cancellationToken);
        return !action.Success || permissionKey == Secured.Permissions.Read
            ? action
            : await CheckContainerForAsync(scope, containerId, Secured.Permissions.Read, cancellationToken);
    }

    private async Task<OperationResult> CheckContainerForAsync(Guid scope, Guid containerId, string permissionKey, CancellationToken cancellationToken)
    {
        var container = _security.Options.Container(Secured.ContainerItemType!)!;
        var inScope = await (Task<bool>)ContainerInScopeMethod.MakeGenericMethod(container.ClrType)
            .Invoke(this, [container, containerId, scope, cancellationToken])!;
        if (!inScope)
            return OperationResult.BadRequest($"This {container.Singular()} is not in the record's scope.");

        var plan = await _security.PlanAsync(Secured, permissionKey, [scope], cancellationToken: cancellationToken);
        if (plan.IsSystem)
            return OperationResult.Ok();

        var decision = plan.Scopes.SingleOrDefault();
        if (decision is { Mode: AccessMode.Off })
            return OperationResult.Ok();

        if (decision is null || !decision.FeatureHeld
            || await EffectiveGrants.AnyAsync(RecordAccessFilter.DenyingRowOf(plan, containerId), cancellationToken)
            || (decision.Mode == AccessMode.Explicit && !await EffectiveGrants.AnyAsync(RecordAccessFilter.AllowingRowOf(plan, containerId), cancellationToken)))
        {
            return OperationResult.Forbidden($"You may not put records in this {container.Singular()}.");
        }

        return OperationResult.Ok();
    }

    private async Task<bool> ContainerInScopeCoreAsync<TContainer>(ContainerType container, Guid id, Guid scope, CancellationToken cancellationToken)
        where TContainer : BaseEntity
    {
        var typed = (ContainerType<TContainer>)container;
        var parameter = Expression.Parameter(typeof(TContainer), "container");
        var body = Expression.AndAlso(
            Expression.Equal(Expression.Property(parameter, nameof(BaseEntity.Id)), Expression.Constant(id)),
            Expression.Equal(ExpressionRebinder.Inline(typed.Scope, parameter), Expression.Constant(scope)));
        return await Context.Set<TContainer>().AsNoTracking()
            .AnyAsync(Expression.Lambda<Func<TContainer, bool>>(body, parameter), cancellationToken);
    }

    #endregion

    #region Helpers

    private static IQueryable<TEntity> Shape(Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper, IQueryable<TEntity> query) =>
        queryShaper is null ? query : queryShaper(query);

    private async Task<List<Guid>> ScopesOfAsync(Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper, CancellationToken cancellationToken)
    {
        var tenantId = TenantContext.TenantId;
        return await Shape(queryShaper, DbSet.AsNoTracking().Where(e => e.TenantId == tenantId))
            .Select(Secured.Scope).Distinct().ToListAsync(cancellationToken);
    }

    /// <summary>The record's scope and access key, or null when it is not one of the tenant's.</summary>
    private async Task<RecordPlace?> PlaceOfAsync(Guid id, CancellationToken cancellationToken)
    {
        var tenantId = TenantContext.TenantId;
        var entity = Expression.Parameter(typeof(TEntity), "record");
        var place = Expression.Lambda<Func<TEntity, RecordPlace>>(
            Expression.New(
                typeof(RecordPlace).GetConstructors()[0],
                ExpressionRebinder.Inline(Secured.Scope, entity),
                ExpressionRebinder.Inline(Secured.AccessKey, entity)),
            entity);
        return await DbSet.AsNoTracking().Where(e => e.TenantId == tenantId && e.Id == id).Select(place).FirstOrDefaultAsync(cancellationToken);
    }

    #endregion
}
