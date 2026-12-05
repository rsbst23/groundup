using System.Linq.Expressions;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Entities;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Repositories;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Repositories.Scopes;

/// <summary>
/// The current-tenant behaviour of <see cref="BaseTenantRepository{TEntity, TDto}"/> for the scoped
/// auth entities (GU-105), which no longer carry a <c>TenantId</c>: reads, updates and deletes are
/// limited to <see cref="TenantFilter"/> for the current tenant, and adds stamp the scope columns with
/// <see cref="StampScope"/>. Scope columns survive updates (<see cref="ScopeProperties"/>).
/// <para>
/// A bridge: tasks 6 to 9 of GU-105 replace it with explicit scope and chain filters.
/// </para>
/// </summary>
/// <typeparam name="TEntity">The entity.</typeparam>
/// <typeparam name="TDto">The DTO.</typeparam>
public abstract class TenantScopedRepository<TEntity, TDto> : BaseRepository<TEntity, TDto>
    where TEntity : BaseEntity
    where TDto : class
{
    private const string TenantRequiredMessage = "A current tenant is required for this operation.";

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantScopedRepository{TEntity, TDto}"/> class.
    /// </summary>
    protected TenantScopedRepository(
        DbContext context,
        ITenantContext tenantContext,
        AuthScopeLevels levels,
        Func<TEntity, TDto> mapToDto,
        Func<TDto, TEntity> mapToEntity)
        : base(context, mapToDto, mapToEntity)
    {
        TenantContext = tenantContext;
        Levels = levels;
    }

    /// <summary>The current tenant.</summary>
    protected ITenantContext TenantContext { get; }

    /// <summary>The System and Tenant level ids.</summary>
    protected AuthScopeLevels Levels { get; }

    /// <summary>The rows that belong to a tenant.</summary>
    /// <param name="tenantId">The tenant id (its scope id).</param>
    /// <param name="tenantLevelId">The Tenant level id.</param>
    protected abstract Expression<Func<TEntity, bool>> TenantFilter(Guid tenantId, Guid tenantLevelId);

    /// <summary>Sets the scope columns of a new row for the tenant.</summary>
    /// <param name="entity">The new row.</param>
    /// <param name="tenantId">The tenant id (its scope id).</param>
    /// <param name="tenantLevelId">The Tenant level id.</param>
    protected abstract void StampScope(TEntity entity, Guid tenantId, Guid tenantLevelId);

    /// <summary>The properties an update through the DTO must not change.</summary>
    protected abstract IReadOnlyList<string> ScopeProperties { get; }

    /// <summary>
    /// The rows a tenant may update or delete; by default <see cref="TenantFilter"/>. Narrower where a
    /// tenant sees rows it does not own (the built-in Admin roles).
    /// </summary>
    /// <param name="tenantId">The tenant id (its scope id).</param>
    /// <param name="tenantLevelId">The Tenant level id.</param>
    protected virtual Expression<Func<TEntity, bool>> WriteFilter(Guid tenantId, Guid tenantLevelId)
        => TenantFilter(tenantId, tenantLevelId);

    private bool HasTenant => TenantContext.TenantId != Guid.Empty;

    /// <summary>The current tenant's rows, for the derived repositories' own queries.</summary>
    protected async Task<IQueryable<TEntity>> TenantRowsAsync(IQueryable<TEntity> query, CancellationToken cancellationToken)
        => query.Where(TenantFilter(TenantContext.TenantId, await Levels.TenantLevelIdAsync(cancellationToken)));

    /// <inheritdoc />
    protected override async Task<OperationResult<PaginatedData<TDto>>> GetAllAsync(
        FilterParams filterParams,
        Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper,
        CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
        {
            return TenantRequired<PaginatedData<TDto>>();
        }

        return await base.GetAllAsync(filterParams, await ComposeAsync(queryShaper, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task<OperationResult<PaginatedData<TResult>>> GetAllAsync<TResult>(
        FilterParams filterParams,
        Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper,
        Expression<Func<TEntity, TResult>> projection,
        ListQueryOptions<TEntity>? options = null,
        CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
        {
            return TenantRequired<PaginatedData<TResult>>();
        }

        return await base.GetAllAsync(
            filterParams, await ComposeAsync(queryShaper, cancellationToken), projection, options, cancellationToken);
    }

    /// <inheritdoc />
    protected override async Task<OperationResult<TDto>> GetByIdAsync(
        Guid id,
        Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper,
        CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
        {
            return TenantRequired<TDto>();
        }

        return await base.GetByIdAsync(id, await ComposeAsync(queryShaper, cancellationToken), cancellationToken);
    }

    /// <inheritdoc />
    public override async Task<OperationResult<TDto>> AddAsync(TDto dto, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
        {
            return TenantRequired<TDto>();
        }

        var entity = MapToEntity(dto);
        StampScope(entity, TenantContext.TenantId, await Levels.TenantLevelIdAsync(cancellationToken));
        try
        {
            DbSet.Add(entity);
            await Context.SaveChangesAsync(cancellationToken);
            return OperationResult<TDto>.Ok(MapToDto(entity), "Created", 201);
        }
        catch (DbUpdateException)
        {
            DiscardRejectedChanges(entity);
            return OperationResult<TDto>.Fail("A conflict occurred while saving the entity.", 409, ErrorCodes.Conflict);
        }
    }

    /// <inheritdoc />
    public override async Task<OperationResult<TDto>> UpdateAsync(Guid id, TDto dto, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
        {
            return TenantRequired<TDto>();
        }

        var entity = await FindForTenantAsync(id, cancellationToken);
        if (entity is null)
        {
            return OperationResult<TDto>.NotFound();
        }

        var entry = Context.Entry(entity);
        var kept = ScopeProperties.ToDictionary(p => p, p => entry.Property(p).CurrentValue);
        try
        {
            entry.CurrentValues.SetValues(MapToEntity(dto));
            KeepManagedValues(entity);
            foreach (var (property, value) in kept)
            {
                entry.Property(property).CurrentValue = value;
            }

            await Context.SaveChangesAsync(cancellationToken);
            return OperationResult<TDto>.Ok(MapToDto(entity));
        }
        catch (DbUpdateException)
        {
            DiscardRejectedChanges(entity);
            return OperationResult<TDto>.Fail("A conflict occurred while updating the entity.", 409, ErrorCodes.Conflict);
        }
    }

    /// <inheritdoc />
    public override async Task<OperationResult> DeleteAsync(Guid id, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
        {
            return OperationResult.Fail(TenantRequiredMessage, 403, ErrorCodes.TenantRequired);
        }

        var entity = await FindForTenantAsync(id, cancellationToken);
        if (entity is null)
        {
            return OperationResult.NotFound();
        }

        DbSet.Remove(entity);
        await Context.SaveChangesAsync(cancellationToken);
        return OperationResult.Ok();
    }

    private async Task<TEntity?> FindForTenantAsync(Guid id, CancellationToken cancellationToken)
    {
        var entity = await DbSet.FindAsync([id], cancellationToken);
        if (entity is null)
        {
            return null;
        }

        var belongs = WriteFilter(TenantContext.TenantId, await Levels.TenantLevelIdAsync(cancellationToken)).Compile();
        return belongs(entity) ? entity : null;
    }

    private async Task<Func<IQueryable<TEntity>, IQueryable<TEntity>>> ComposeAsync(
        Func<IQueryable<TEntity>, IQueryable<TEntity>>? queryShaper, CancellationToken cancellationToken)
    {
        var filter = TenantFilter(TenantContext.TenantId, await Levels.TenantLevelIdAsync(cancellationToken));
        return queryShaper is null
            ? q => q.Where(filter)
            : q => queryShaper(q.Where(filter));
    }

    private static OperationResult<T> TenantRequired<T>()
        => OperationResult<T>.Fail(TenantRequiredMessage, 403, ErrorCodes.TenantRequired);
}
