using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Data.Postgres.Scopes;

/// <summary>
/// The Tenant level's hierarchy over <c>AuthTenants</c> (GU-105). A tenant's parent is its
/// <c>ParentTenantId</c>, or System for a top-level tenant; System's tenant children are the top-level
/// tenants and a tenant's are its child tenants.
/// <list type="bullet">
///   <item>A soft-deleted tenant is not a scope. Its children keep it in their chain, as the GU-103
///   permission chain does.</item>
///   <item>The seeded System tenant row (<see cref="AuthRoleNames.SystemTenantId"/>, the same id as
///   <see cref="ScopeIds.System"/>) is never a tenant scope; it goes away in GU-105b.</item>
/// </list>
/// </summary>
public sealed class TenantScopeHierarchy : IScopeHierarchy
{
    private readonly AuthDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="TenantScopeHierarchy"/> class.
    /// </summary>
    /// <param name="context">The auth database context.</param>
    public TenantScopeHierarchy(AuthDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public string LevelKey => ScopeLevelKeys.Tenant;

    /// <inheritdoc />
    /// <remarks>One recursive query, limited to <see cref="IScopeChainService.MaxDepth"/> tenants.</remarks>
    public async Task<IReadOnlyList<ScopeNodeInfo>> GetAncestorsAsync(Guid scopeId, CancellationToken cancellationToken = default)
    {
        if (scopeId == AuthRoleNames.SystemTenantId)
        {
            return [];
        }

        const int lastDepth = IScopeChainService.MaxDepth;
        var rows = await _context.Database
            .SqlQuery<AncestorRow>($"""
                WITH RECURSIVE chain AS (
                    SELECT "Id", "Name", "Slug", "ParentTenantId", "IsDeleted", "TenantType", "ProvisioningStartedAt", 0 AS "Depth"
                    FROM "AuthTenants"
                    WHERE "Id" = {scopeId}
                    UNION ALL
                    SELECT t."Id", t."Name", t."Slug", t."ParentTenantId", t."IsDeleted", t."TenantType", t."ProvisioningStartedAt", c."Depth" + 1
                    FROM "AuthTenants" t
                    JOIN chain c ON t."Id" = c."ParentTenantId"
                    WHERE c."Depth" < {lastDepth}
                )
                SELECT "Id", "Name", "Slug", "ParentTenantId", "IsDeleted", "TenantType", "ProvisioningStartedAt", "Depth" FROM chain
                """)
            .ToListAsync(cancellationToken);

        var ordered = rows.OrderBy(r => r.Depth).ToList();
        if (ordered.Count == 0 || ordered[0].IsDeleted)
        {
            return [];
        }

        // With the tags (GU-69): the scope an address resolves to tells its enterprise organization apart, as lists do
        return ordered.Select(r => ToInfo(r.Id, r.Name, r.Slug, r.ParentTenantId, TagsOf((TenantType)r.TenantType, r.ProvisioningStartedAt))).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScopeNodeInfo>> GetNodesAsync(IReadOnlyCollection<Guid> scopeIds, CancellationToken cancellationToken = default)
    {
        var ids = scopeIds.Where(id => id != AuthRoleNames.SystemTenantId).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var tenants = await _context.Tenants
            .AsNoTracking()
            .Where(t => ids.Contains(t.Id))
            .Select(t => new { t.Id, t.Name, t.Slug, t.ParentTenantId, t.TenantType, t.ProvisioningStartedAt })
            .ToListAsync(cancellationToken);

        return tenants.Select(t => ToInfo(t.Id, t.Name, t.Slug, t.ParentTenantId, TagsOf(t.TenantType, t.ProvisioningStartedAt))).ToList();
    }

    /// <inheritdoc />
    public async Task<PaginatedData<ScopeNodeInfo>> GetChildrenAsync(
        string parentLevelKey, Guid parentScopeId, FilterParams filter, IReadOnlyCollection<Guid>? onlyScopeIds = null,
        CancellationToken cancellationToken = default)
    {
        var query = _context.Tenants.AsNoTracking().Where(t => t.Id != AuthRoleNames.SystemTenantId);
        if (parentLevelKey == ScopeLevelKeys.System && parentScopeId == ScopeIds.System)
        {
            query = query.Where(t => t.ParentTenantId == null);
        }
        else if (parentLevelKey == ScopeLevelKeys.Tenant)
        {
            query = query.Where(t => t.ParentTenantId == parentScopeId);
        }
        else
        {
            return ScopeNodePages.Empty(filter);
        }

        if (onlyScopeIds is not null)
        {
            query = query.Where(t => onlyScopeIds.Contains(t.Id));
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var pattern = $"%{EscapeLike(filter.SearchTerm.Trim())}%";
            query = query.Where(t => EF.Functions.ILike(t.Name, pattern, "\\"));
        }

        var total = await query.CountAsync(cancellationToken);
        var page = await query
            .OrderBy(t => t.Name)
            .ThenBy(t => t.Id)
            .Skip((filter.PageNumber - 1) * filter.PageSize)
            .Take(filter.PageSize)
            .Select(t => new { t.Id, t.Name, t.Slug, t.ParentTenantId, t.TenantType, t.ProvisioningStartedAt })
            .ToListAsync(cancellationToken);

        return ScopeNodePages.From(
            page.Select(t => ToInfo(t.Id, t.Name, t.Slug, t.ParentTenantId, TagsOf(t.TenantType, t.ProvisioningStartedAt))).ToList(), total, filter);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScopeNodeInfo>> SearchAsync(string term, int limit, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(term) || limit <= 0)
        {
            return [];
        }
        var pattern = $"%{EscapeLike(term.Trim())}%";
        var tenants = await _context.Tenants
            .AsNoTracking()
            .Where(t => t.Id != AuthRoleNames.SystemTenantId && EF.Functions.ILike(t.Name, pattern, "\\"))
            .OrderBy(t => t.Name)
            .ThenBy(t => t.Id)
            .Take(limit)
            .Select(t => new { t.Id, t.Name, t.Slug, t.ParentTenantId, t.TenantType, t.ProvisioningStartedAt })
            .ToListAsync(cancellationToken);
        return tenants.Select(t => ToInfo(t.Id, t.Name, t.Slug, t.ParentTenantId, TagsOf(t.TenantType, t.ProvisioningStartedAt))).ToList();
    }

    /// <inheritdoc />
    /// <remarks>
    /// Slugs are unique across every organization and stored in lower case, so the parent is not used
    /// and the lookup uses the slug's unique index. Inactive and soft-deleted organizations are not found.
    /// </remarks>
    public async Task<ScopeNodeInfo?> FindByKeyAsync(string parentLevelKey, Guid parentScopeId, string key, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return null;
        }

        var slug = key.Trim().ToLowerInvariant();
        var tenant = await _context.Tenants
            .AsNoTracking()
            .Where(t => t.Slug == slug && t.IsActive && t.Id != AuthRoleNames.SystemTenantId)
            .Select(t => new { t.Id, t.Name, t.Slug, t.ParentTenantId, t.TenantType, t.ProvisioningStartedAt })
            .FirstOrDefaultAsync(cancellationToken);
        return tenant is null ? null : ToInfo(tenant.Id, tenant.Name, tenant.Slug, tenant.ParentTenantId, TagsOf(tenant.TenantType, tenant.ProvisioningStartedAt));
    }

    private static ScopeNodeInfo ToInfo(Guid id, string name, string slug, Guid? parentTenantId, IReadOnlyList<string>? tags = null)
        => parentTenantId is { } parent && parent != AuthRoleNames.SystemTenantId
            ? new ScopeNodeInfo(id, name, ScopeLevelKeys.Tenant, parent, slug, tags)
            : new ScopeNodeInfo(id, name, ScopeLevelKeys.System, ScopeIds.System, slug, tags);

    /// <summary>
    /// An enterprise organization's labels (GU-69): <c>enterprise</c>, and <c>provisioning</c> while it is being
    /// created. Only System-level lists show a Provisioning organization: nobody is a member of one yet.
    /// </summary>
    private static IReadOnlyList<string>? TagsOf(TenantType type, DateTime? provisioningStartedAt)
        => type != TenantType.Enterprise
            ? null
            : provisioningStartedAt is null
                ? [TenantTags.Enterprise]
                : [TenantTags.Enterprise, TenantTags.Provisioning];

    private static string EscapeLike(string value)
        => value.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");

    /// <summary>One row of the recursive query.</summary>
    internal sealed class AncestorRow
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public string Slug { get; set; } = string.Empty;

        public Guid? ParentTenantId { get; set; }

        public bool IsDeleted { get; set; }

        public int TenantType { get; set; }

        public DateTime? ProvisioningStartedAt { get; set; }

        public int Depth { get; set; }
    }
}
