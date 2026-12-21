using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Models;

namespace GroundUp.Auth.Services.Membership;

/// <summary>
/// Builds and pages the rows of a member's permission explanation (GU-103). The rows come from the
/// same <see cref="EffectivePermissions"/> the checks use, so the two cannot disagree. Paged in memory:
/// the catalogue is hundreds or thousands of keys, read in one query, so a page costs a fixed number
/// of queries whatever its size.
/// </summary>
internal static class EffectivePermissionRows
{
    /// <summary>One row per catalogue permission.</summary>
    public static List<EffectivePermissionDto> Build(
        EffectivePermissionsReport report,
        IEnumerable<PermissionDto> catalogue,
        IReadOnlyDictionary<Guid, string> scopeNames)
    {
        var permissions = report.Permissions;
        var byKey = permissions.Grants
            .Where(g => g.PermissionKey is not null)
            .ToLookup(g => g.PermissionKey!, StringComparer.Ordinal);
        var adminSources = permissions.Grants
            .Where(g => g.IsBuiltIn)
            .DistinctBy(g => (g.ScopeId, g.RoleId))
            .Select(g => Source(g, scopeNames, applies: true, withPolicy: false))
            .ToList();

        return catalogue.Select(p =>
        {
            if (report.IsSystemAdmin)
            {
                return Row(p, EffectiveDecision.Allowed, EffectiveReason.SuperAdmin, []);
            }

            var grants = byKey[p.Key].ToList();
            var denies = grants.Where(g => g.Effect == PermissionEffect.Deny).ToList();
            var applyingDenies = denies.Where(g => !permissions.AdminScopeIds.Contains(g.ScopeId)).ToList();
            var ignoredDenies = denies.Except(applyingDenies).Select(g => Source(g, scopeNames, applies: false)).ToList();
            var allows = grants.Where(g => g.Effect == PermissionEffect.Allow).Select(g => Source(g, scopeNames, applies: true)).ToList();

            if (applyingDenies.Count > 0)
            {
                return Row(p, EffectiveDecision.Denied, EffectiveReason.Policy,
                    applyingDenies.Select(g => Source(g, scopeNames, applies: true)).Concat(ignoredDenies).ToList());
            }

            if (permissions.AllowAll)
            {
                return Row(p, EffectiveDecision.Allowed, EffectiveReason.TenantAdmin, adminSources.Concat(allows).Concat(ignoredDenies).ToList());
            }

            return allows.Count > 0
                ? Row(p, EffectiveDecision.Allowed, EffectiveReason.Policy, allows.Concat(ignoredDenies).ToList())
                : Row(p, EffectiveDecision.NotGranted, EffectiveReason.None, ignoredDenies);
        }).ToList();
    }

    /// <summary>
    /// Filters (<c>module</c>, <c>effect</c> by name or number; several effects with <c>multiValueFilters[effect]</c>), searches (key and name), sorts
    /// (<c>key</c>, <c>name</c>, <c>module</c>, <c>effect</c>; module then key by default, key as the
    /// tie-breaker) and pages the rows. Other fields are ignored.
    /// </summary>
    public static PaginatedData<EffectivePermissionDto> Page(IEnumerable<EffectivePermissionDto> rows, FilterParams filter)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = rows;

        foreach (var (field, value) in filter.Filters)
        {
            if (field.Equals("module", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(r => string.Equals(r.Module, value, StringComparison.OrdinalIgnoreCase));
            }
            else if (field.Equals("effect", StringComparison.OrdinalIgnoreCase))
            {
                query = Enum.TryParse<EffectiveDecision>(value, ignoreCase: true, out var effect) && Enum.IsDefined(effect)
                    ? query.Where(r => r.Effect == effect)
                    : query.Where(_ => false);
            }
        }

        // Several effects at once (GU-92B: the Effect column's filter); any value that is not an effect matches nothing
        foreach (var (field, values) in filter.MultiValueFilters)
        {
            if (field.Equals("effect", StringComparison.OrdinalIgnoreCase))
            {
                var effects = values
                    .Select(v => Enum.TryParse<EffectiveDecision>(v, ignoreCase: true, out var effect) && Enum.IsDefined(effect) ? effect : (EffectiveDecision?)null)
                    .OfType<EffectiveDecision>()
                    .ToHashSet();
                query = query.Where(r => effects.Contains(r.Effect));
            }
        }

        if (!string.IsNullOrWhiteSpace(filter.SearchTerm))
        {
            var term = filter.SearchTerm.Trim();
            query = query.Where(r => r.Key.Contains(term, StringComparison.OrdinalIgnoreCase)
                || r.Name.Contains(term, StringComparison.OrdinalIgnoreCase));
        }

        var list = query.ToList();
        var ordered = Order(list, filter.SortBy);
        return new PaginatedData<EffectivePermissionDto>
        {
            Items = ordered.Skip((filter.PageNumber - 1) * filter.PageSize).Take(filter.PageSize).ToList(),
            PageNumber = filter.PageNumber,
            PageSize = filter.PageSize,
            TotalRecords = list.Count
        };
    }

    private static IEnumerable<EffectivePermissionDto> Order(List<EffectivePermissionDto> rows, string? sortBy)
    {
        IOrderedEnumerable<EffectivePermissionDto>? ordered = null;
        foreach (var column in (sortBy ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = column.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            Func<EffectivePermissionDto, object>? key = parts[0].ToLowerInvariant() switch
            {
                "key" => r => r.Key,
                "name" => r => r.Name,
                "module" => r => r.Module,
                "effect" => r => r.Effect,
                _ => null
            };
            if (key is null)
            {
                continue;
            }

            var descending = parts.Length > 1 && parts[1].Equals("desc", StringComparison.OrdinalIgnoreCase);
            ordered = ordered is null
                ? descending ? rows.OrderByDescending(key, Comparer) : rows.OrderBy(key, Comparer)
                : descending ? ordered.ThenByDescending(key, Comparer) : ordered.ThenBy(key, Comparer);
        }

        ordered ??= rows.OrderBy(r => r.Module, StringComparer.Ordinal);
        return ordered.ThenBy(r => r.Key, StringComparer.Ordinal);
    }

    private static readonly Comparer<object> Comparer = Comparer<object>.Create((a, b) => a switch
    {
        string s => string.Compare(s, (string)b, StringComparison.OrdinalIgnoreCase),
        IComparable c => c.CompareTo(b),
        _ => 0
    });

    private static EffectivePermissionDto Row(PermissionDto p, EffectiveDecision effect, EffectiveReason reason, List<PermissionSourceDto> sources)
        => new(p.Key, p.Name, p.Module, effect, reason, sources
            .OrderBy(s => s.TenantName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.RoleName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => s.PolicyName ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .ToList());

    private static PermissionSourceDto Source(ScopedGrantDto g, IReadOnlyDictionary<Guid, string> scopeNames, bool applies, bool withPolicy = true)
        => new(
            g.ScopeId,
            scopeNames.GetValueOrDefault(g.ScopeId, string.Empty),
            g.RoleId,
            g.RoleName,
            withPolicy ? g.PolicyId : null,
            withPolicy ? g.PolicyName : null,
            withPolicy ? g.Effect : null,
            applies,
            g.ImplicitFromScopeId,
            g.ImplicitFromScopeId is { } parent ? scopeNames.GetValueOrDefault(parent) : null);
}
