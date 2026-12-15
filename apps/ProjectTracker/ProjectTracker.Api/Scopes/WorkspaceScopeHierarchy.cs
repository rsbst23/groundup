using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using ProjectTracker.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace ProjectTracker.Api.Scopes;

/// <summary>
/// The sample's Workspace level (GU-105): each <c>Workspace</c> is a workspace whose parent is its
/// tenant. Workspaces do not nest. Shows how an application adds a level below Tenant:
/// <code>
/// services.AddGroundUpScopes(l => l.AddLevel(WorkspaceScopeHierarchy.Key, "Workspace", ScopeLevelKeys.Tenant, inheritsRoles: false));
/// services.AddScopeHierarchy&lt;WorkspaceScopeHierarchy&gt;();
/// </code>
/// Reads go straight to the context (no tenant filter): the hierarchy answers structure, callers check access.
/// </summary>
public sealed class WorkspaceScopeHierarchy : IScopeHierarchy
{
    /// <summary>The Workspace level's key.</summary>
    public const string Key = "workspace";

    private readonly ProjectTrackerDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="WorkspaceScopeHierarchy"/> class.
    /// </summary>
    /// <param name="context">The sample's context.</param>
    public WorkspaceScopeHierarchy(ProjectTrackerDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public string LevelKey => Key;

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScopeNodeInfo>> GetAncestorsAsync(Guid scopeId, CancellationToken cancellationToken = default)
        => await GetNodesAsync([scopeId], cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScopeNodeInfo>> GetNodesAsync(IReadOnlyCollection<Guid> scopeIds, CancellationToken cancellationToken = default)
    {
        var ids = scopeIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var workspaces = await _context.Workspaces
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.TenantId, p.Key })
            .ToListAsync(cancellationToken);

        return workspaces.Select(p => ToInfo(p.Id, p.Name, p.TenantId, p.Key)).ToList();
    }

    /// <inheritdoc />
    public async Task<PaginatedData<ScopeNodeInfo>> GetChildrenAsync(
        string parentLevelKey, Guid parentScopeId, FilterParams filter, IReadOnlyCollection<Guid>? onlyScopeIds = null,
        CancellationToken cancellationToken = default)
    {
        if (parentLevelKey != ScopeLevelKeys.Tenant)
        {
            return ScopeNodePages.Empty(filter);
        }

        var query = _context.Workspaces.AsNoTracking().Where(p => p.TenantId == parentScopeId);
        if (onlyScopeIds is not null)
        {
            query = query.Where(p => onlyScopeIds.Contains(p.Id));
        }
        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            // GU-117: a project is found by its name or its key, as in Jira
            var term = filter.SearchTerm.Trim().ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(term) || p.Key.ToLower().Contains(term));
        }

        var total = await query.CountAsync(cancellationToken);
        var page = await query
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(p => new { p.Id, p.Name, p.TenantId, p.Key })
            .ToListAsync(cancellationToken);

        return ScopeNodePages.From(page.Select(p => ToInfo(p.Id, p.Name, p.TenantId, p.Key)).ToList(), total, filter);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScopeNodeInfo>> SearchAsync(string term, int limit, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(term) || limit <= 0)
        {
            return [];
        }
        var lower = term.Trim().ToLower();
        var workspaces = await _context.Workspaces
            .AsNoTracking()
            .Where(p => p.Name.ToLower().Contains(lower) || p.Key.ToLower().Contains(lower))
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Take(limit)
            .Select(p => new { p.Id, p.Name, p.TenantId, p.Key })
            .ToListAsync(cancellationToken);
        return workspaces.Select(p => ToInfo(p.Id, p.Name, p.TenantId, p.Key)).ToList();
    }

    /// <inheritdoc />
    public async Task<ScopeNodeInfo?> FindByKeyAsync(string parentLevelKey, Guid parentScopeId, string key, CancellationToken cancellationToken = default)
    {
        if (parentLevelKey != ScopeLevelKeys.Tenant || string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        // Keys are stored in upper case: the (tenant, key) unique index answers
        var upper = key.Trim().ToUpperInvariant();
        var workspace = await _context.Workspaces
            .AsNoTracking()
            .Where(p => p.TenantId == parentScopeId && p.Key == upper)
            .Select(p => new { p.Id, p.Name, p.TenantId, p.Key })
            .FirstOrDefaultAsync(cancellationToken);
        return workspace is null ? null : ToInfo(workspace.Id, workspace.Name, workspace.TenantId, workspace.Key);
    }

    private static ScopeNodeInfo ToInfo(Guid id, string name, Guid tenantId, string key)
        => new(id, name, ScopeLevelKeys.Tenant, tenantId, key);
}
