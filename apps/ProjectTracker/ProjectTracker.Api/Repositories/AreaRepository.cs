using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Repositories;
using Microsoft.EntityFrameworkCore;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Mappers;

namespace ProjectTracker.Api.Repositories;

/// <inheritdoc cref="IAreaRepository" />
public sealed class AreaRepository : BaseTenantRepository<Area, AreaDto>, IAreaRepository
{
    private readonly ProjectTrackerDbContext _context;

    public AreaRepository(ProjectTrackerDbContext context, ITenantContext tenantContext)
        : base(context, tenantContext, AreaMapper.ToDto, AreaMapper.ToEntity)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<AreaDto>>> ListAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return TenantRequired<IReadOnlyList<AreaDto>>();
        var tenantId = TenantContext.TenantId;
        var areas = await DbSet.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.ProjectId == projectId)
            .ToListAsync(cancellationToken);
        return OperationResult<IReadOnlyList<AreaDto>>.Ok(TreeOrder(areas).Select(AreaMapper.ToDto).ToList());
    }

    /// <inheritdoc />
    public async Task<AreaDto?> FindAsync(Guid projectId, Guid areaId, CancellationToken cancellationToken = default)
    {
        if (!HasTenant)
            return null;
        var tenantId = TenantContext.TenantId;
        var area = await DbSet.AsNoTracking()
            .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.ProjectId == projectId && a.Id == areaId, cancellationToken);
        return area is null ? null : AreaMapper.ToDto(area);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> ChainAsync(Guid projectId, Guid areaId, CancellationToken cancellationToken = default)
    {
        var tenantId = TenantContext.TenantId;
        var parents = await DbSet.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.ProjectId == projectId)
            .Select(a => new { a.Id, a.ParentId })
            .ToDictionaryAsync(a => a.Id, a => a.ParentId, cancellationToken);
        var chain = new List<Guid>();
        for (Guid? current = areaId; current is Guid id && parents.ContainsKey(id) && !chain.Contains(id); current = parents[id])
            chain.Add(id);
        return chain;
    }

    /// <inheritdoc />
    public async Task<bool> NameTakenAsync(Guid projectId, Guid? parentId, string name, Guid? exceptId, CancellationToken cancellationToken = default)
    {
        var tenantId = TenantContext.TenantId;
        var lower = name.ToLower();
        return await DbSet.AsNoTracking().AnyAsync(
            a => a.TenantId == tenantId && a.ProjectId == projectId && a.ParentId == parentId
                && a.Name.ToLower() == lower && a.Id != exceptId,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<int> NextOrderAsync(Guid projectId, Guid? parentId, CancellationToken cancellationToken = default)
    {
        var tenantId = TenantContext.TenantId;
        var last = await DbSet.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.ProjectId == projectId && a.ParentId == parentId)
            .MaxAsync(a => (int?)a.Order, cancellationToken);
        return last is null ? 0 : last.Value + 1;
    }

    /// <inheritdoc />
    public Task<bool> HasChildrenAsync(Guid areaId, CancellationToken cancellationToken = default)
        => DbSet.AsNoTracking().AnyAsync(a => a.ParentId == areaId, cancellationToken);

    /// <inheritdoc />
    public Task<bool> HasIssuesAsync(Guid areaId, CancellationToken cancellationToken = default)
        => _context.Issues.AsNoTracking().AnyAsync(i => i.AreaId == areaId, cancellationToken);

    /// <summary>Parents before children, siblings by order then name.</summary>
    private static IEnumerable<Area> TreeOrder(List<Area> areas)
    {
        var children = areas.ToLookup(a => a.ParentId);
        var ids = areas.Select(a => a.Id).ToHashSet();
        // An area whose parent is not among them (never expected) is listed at the top rather than lost
        var stack = new Stack<Area>(Sorted(areas.Where(a => a.ParentId is null || !ids.Contains(a.ParentId.Value))).Reverse());
        while (stack.Count > 0)
        {
            var area = stack.Pop();
            yield return area;
            foreach (var child in Sorted(children[area.Id]).Reverse())
                stack.Push(child);
        }

        static IEnumerable<Area> Sorted(IEnumerable<Area> list) => list.OrderBy(a => a.Order).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase);
    }
}
