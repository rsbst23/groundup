using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;

using GroundUp.Tests.Host.Data;

namespace GroundUp.Tests.Host.Teams;

/// <summary>
/// The test host's Team level (GU-105): each <c>Team</c> is a team whose parent is its
/// tenant. Teams do not nest. Shows how an application adds a level below Tenant:
/// <code>
/// services.AddGroundUpScopes(l => l.AddLevel(TeamScopeHierarchy.Key, "Team", ScopeLevelKeys.Tenant, inheritsRoles: false));
/// services.AddScopeHierarchy&lt;TeamScopeHierarchy&gt;();
/// </code>
/// Reads go straight to the context (no tenant filter): the hierarchy answers structure, callers check access.
/// </summary>
public sealed class TeamScopeHierarchy : IScopeHierarchy
{
    /// <summary>The Team level's key.</summary>
    public const string Key = "team";

    private readonly HostDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="TeamScopeHierarchy"/> class.
    /// </summary>
    /// <param name="context">The host's context.</param>
    public TeamScopeHierarchy(HostDbContext context)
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

        var teams = await _context.Teams
            .AsNoTracking()
            .Where(p => ids.Contains(p.Id))
            .Select(p => new { p.Id, p.Name, p.TenantId, p.Key })
            .ToListAsync(cancellationToken);

        return teams.Select(p => ToInfo(p.Id, p.Name, p.TenantId, p.Key)).ToList();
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

        var query = _context.Teams.AsNoTracking().Where(p => p.TenantId == parentScopeId);
        if (onlyScopeIds is not null)
        {
            query = query.Where(p => onlyScopeIds.Contains(p.Id));
        }
        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var term = filter.SearchTerm.Trim().ToLower();
            query = query.Where(p => p.Name.ToLower().Contains(term));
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
        var teams = await _context.Teams
            .AsNoTracking()
            .Where(p => p.Name.ToLower().Contains(lower))
            .OrderBy(p => p.Name)
            .ThenBy(p => p.Id)
            .Take(limit)
            .Select(p => new { p.Id, p.Name, p.TenantId, p.Key })
            .ToListAsync(cancellationToken);
        return teams.Select(p => ToInfo(p.Id, p.Name, p.TenantId, p.Key)).ToList();
    }

    /// <inheritdoc />
    public async Task<ScopeNodeInfo?> FindByKeyAsync(string parentLevelKey, Guid parentScopeId, string key, CancellationToken cancellationToken = default)
    {
        if (parentLevelKey != ScopeLevelKeys.Tenant || string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        // Keys are stored in upper case
        var upper = key.Trim().ToUpperInvariant();
        var team = await _context.Teams
            .AsNoTracking()
            .Where(p => p.TenantId == parentScopeId && p.Key == upper)
            .Select(p => new { p.Id, p.Name, p.TenantId, p.Key })
            .FirstOrDefaultAsync(cancellationToken);
        return team is null ? null : ToInfo(team.Id, team.Name, team.TenantId, team.Key);
    }

    private static ScopeNodeInfo ToInfo(Guid id, string name, Guid tenantId, string? key)
        => new(id, name, ScopeLevelKeys.Tenant, tenantId, key);
}
