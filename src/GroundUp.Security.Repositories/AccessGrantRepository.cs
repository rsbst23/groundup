using System.Linq.Expressions;
using System.Reflection;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Entities;
using GroundUp.Core.Results;
using GroundUp.Security.Core;
using GroundUp.Security.Core.Configuration;
using GroundUp.Security.Core.Dtos;
using GroundUp.Security.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Security.Repositories;

/// <summary>
/// <see cref="IAccessGrantRepository"/> over the context that holds the secured records (GU-40). Grants are filtered by
/// the current tenant. Waiting changes are found by scope only: the background run that applies them has no request
/// tenant, and the service checks the caller's permission at the scope before listing or applying.
/// </summary>
public sealed class AccessGrantRepository : IAccessGrantRepository
{
    private static readonly MethodInfo ScopeOfMethod = typeof(AccessGrantRepository)
        .GetMethod(nameof(ScopeOfCoreAsync), BindingFlags.NonPublic | BindingFlags.Instance)!;

    private readonly DbContext _context;
    private readonly ITenantContext _tenant;
    private readonly SecurityOptions _options;
    private readonly TimeProvider _time;
    private readonly ICurrentUser _user;

    /// <summary>Initializes a new instance of the <see cref="AccessGrantRepository"/> class.</summary>
    public AccessGrantRepository(DbContext context, ITenantContext tenant, SecurityOptions options, TimeProvider time, ICurrentUser user)
    {
        _context = context;
        _tenant = tenant;
        _options = options;
        _time = time;
        _user = user;
    }

    private IQueryable<AccessGrant> Grants
    {
        get
        {
            var tenantId = _tenant.TenantId;
            return _context.Set<AccessGrant>().AsNoTracking().Where(g => g.TenantId == tenantId);
        }
    }

    /// <inheritdoc />
    public async Task<OperationResult<Guid>> FindItemScopeAsync(string itemType, Guid itemId, CancellationToken cancellationToken = default)
    {
        Type? clrType = _options.Container(itemType)?.ClrType
            ?? _options.SecuredTypes.FirstOrDefault(s => s.UsesRecordGrants && s.ItemType == itemType)?.ClrType;
        if (clrType is null)
            return OperationResult<Guid>.NotFound();

        var expression = _options.Container(itemType)?.ScopeExpression
            ?? _options.SecuredTypes.First(s => s.ItemType == itemType).ScopeExpression;
        var scope = await (Task<Guid?>)ScopeOfMethod.MakeGenericMethod(clrType).Invoke(this, [expression, itemId, cancellationToken])!;
        return scope is Guid found ? OperationResult<Guid>.Ok(found) : OperationResult<Guid>.NotFound();
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<AccessGrantDto>>> ListForItemAsync(string itemType, Guid itemId, CancellationToken cancellationToken = default)
    {
        var own = await Grants.Where(g => g.ItemType == itemType && g.ItemId == itemId).ToListAsync(cancellationToken);
        var inherited = await (
            from e in _context.Set<EffectiveGrant>().AsNoTracking()
            where e.ItemId == itemId && e.SourceItemId != itemId
            join g in Grants on new { Item = e.SourceItemId, e.RoleId, e.PolicyId } equals new { Item = g.ItemId, g.RoleId, g.PolicyId }
            select g).ToListAsync(cancellationToken);
        IReadOnlyList<AccessGrantDto> all = own.Select(g => ToDto(g, inherited: false))
            .Concat(inherited.Select(g => ToDto(g, inherited: true)))
            .ToList();
        return OperationResult<IReadOnlyList<AccessGrantDto>>.Ok(all);
    }

    /// <inheritdoc />
    public async Task<OperationResult<AccessGrantDto>> GetAsync(Guid grantId, CancellationToken cancellationToken = default)
    {
        var grant = await Grants.FirstOrDefaultAsync(g => g.Id == grantId, cancellationToken);
        return grant is null ? OperationResult<AccessGrantDto>.NotFound() : OperationResult<AccessGrantDto>.Ok(ToDto(grant, inherited: false));
    }

    /// <inheritdoc />
    public async Task<OperationResult<AccessGrantDto>> AddAsync(AccessGrant grant, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(grant);
        grant.TenantId = _tenant.TenantId;
        if (await Grants.AnyAsync(g => g.ItemType == grant.ItemType && g.ItemId == grant.ItemId && g.RoleId == grant.RoleId && g.PolicyId == grant.PolicyId, cancellationToken))
            return OperationResult<AccessGrantDto>.Fail("This role already has this policy here.", 409, ErrorCodes.Conflict);

        _context.Set<AccessGrant>().Add(grant);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            _context.Entry(grant).State = EntityState.Detached;
            return OperationResult<AccessGrantDto>.Fail("This role already has this policy here.", 409, ErrorCodes.Conflict);
        }

        return OperationResult<AccessGrantDto>.Ok(ToDto(grant, inherited: false), "Created", 201);
    }

    /// <inheritdoc />
    public async Task<OperationResult> RemoveAsync(Guid grantId, CancellationToken cancellationToken = default)
    {
        var tenantId = _tenant.TenantId;
        var removed = await _context.Set<AccessGrant>().Where(g => g.TenantId == tenantId && g.Id == grantId).ExecuteDeleteAsync(cancellationToken);
        return removed == 0 ? OperationResult.NotFound() : OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult> AddPendingAsync(Guid scopeId, string itemType, Guid rootItemId, CancellationToken cancellationToken = default)
    {
        _context.Set<AccessRecompute>().Add(new AccessRecompute
        {
            TenantId = _tenant.TenantId,
            ScopeId = scopeId,
            ItemType = itemType,
            RootItemId = rootItemId,
            RequestedAt = _time.GetUtcNow().UtcDateTime,
            RequestedBy = _user.UserId == Guid.Empty ? null : _user.UserId.ToString(),
            Status = AccessRecomputeStatus.Pending,
        });
        await _context.SaveChangesAsync(cancellationToken);
        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<PendingAccessChangeDto>>> ListPendingAsync(Guid scopeId, CancellationToken cancellationToken = default)
    {
        IReadOnlyList<PendingAccessChangeDto> pending = await _context.Set<AccessRecompute>().AsNoTracking()
            .Where(r => r.ScopeId == scopeId && r.Status != AccessRecomputeStatus.Applied)
            .OrderBy(r => r.RequestedAt).ThenBy(r => r.Id)
            .Select(r => new PendingAccessChangeDto(r.Id, r.ItemType, r.RootItemId, r.RequestedAt, r.RequestedBy, r.Status))
            .ToListAsync(cancellationToken);
        return OperationResult<IReadOnlyList<PendingAccessChangeDto>>.Ok(pending);
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<PendingAccessChangeDto>>> TakePendingAsync(Guid scopeId, CancellationToken cancellationToken = default)
    {
        await _context.Set<AccessRecompute>()
            .Where(r => r.ScopeId == scopeId && r.Status == AccessRecomputeStatus.Pending)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, AccessRecomputeStatus.Applying), cancellationToken);
        return await ListPendingAsync(scopeId, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult> MarkAppliedAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken = default)
    {
        var wanted = ids.ToArray();
        var now = _time.GetUtcNow().UtcDateTime;
        await _context.Set<AccessRecompute>()
            .Where(r => wanted.Contains(r.Id))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, AccessRecomputeStatus.Applied).SetProperty(r => r.AppliedAt, now), cancellationToken);
        return OperationResult.Ok();
    }

    private async Task<Guid?> ScopeOfCoreAsync<TItem>(LambdaExpression scope, Guid itemId, CancellationToken cancellationToken)
        where TItem : BaseEntity
    {
        var item = Expression.Parameter(typeof(TItem), "item");
        Expression where = Expression.Equal(Expression.Property(item, nameof(BaseEntity.Id)), Expression.Constant(itemId));
        if (typeof(ITenantEntity).IsAssignableFrom(typeof(TItem)))
        {
            // An item of another tenant does not exist for this one
            where = Expression.AndAlso(where, Expression.Equal(Expression.Property(item, nameof(ITenantEntity.TenantId)), Expression.Constant(_tenant.TenantId)));
        }

        var select = Expression.Lambda<Func<TItem, Guid?>>(Expression.Convert(ExpressionRebinder.Inline(scope, item), typeof(Guid?)), item);
        return await _context.Set<TItem>().AsNoTracking()
            .Where(Expression.Lambda<Func<TItem, bool>>(where, item))
            .Select(select)
            .FirstOrDefaultAsync(cancellationToken);
    }

    private static AccessGrantDto ToDto(AccessGrant g, bool inherited) =>
        new(g.Id, g.ItemType, g.ItemId, g.ScopeId, g.RoleId, g.PolicyId, inherited);
}
