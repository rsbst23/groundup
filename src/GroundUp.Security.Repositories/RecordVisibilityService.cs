using GroundUp.Core.Security;
using GroundUp.Security.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Security.Repositories;

/// <summary>
/// <see cref="IRecordVisibility"/> over the context that holds the effective grants (GU-40, gap Q1): the plan for the type's
/// read permission at the scopes, with the lists of the Two-step query (the items the reader may see, and those they are
/// denied), so another module filters its rows by them in its own database. A type that is not secured is all visible.
/// </summary>
public sealed class RecordVisibilityService : IRecordVisibility
{
    private readonly DbContext _context;
    private readonly RecordSecurity _security;

    /// <summary>Initializes a new instance of the <see cref="RecordVisibilityService"/> class.</summary>
    public RecordVisibilityService(DbContext context, RecordSecurity security)
    {
        _context = context;
        _security = security;
    }

    /// <inheritdoc />
    public IReadOnlyCollection<string> SecuredRecordTypes => _security.Options.SecuredTypes.Select(s => s.ItemType).ToList();

    /// <inheritdoc />
    public async Task<RecordVisibility> ForAsync(string recordType, IReadOnlyCollection<Guid> scopeIds, CancellationToken cancellationToken = default)
    {
        var type = _security.Options.SecuredTypes.FirstOrDefault(s => s.ItemType == recordType);
        if (type is null)
        {
            return new RecordVisibility(recordType, true, [], [], [], false);
        }

        var plan = await _security.PlanAsync(type, type.Permissions.Read, scopeIds, cancellationToken: cancellationToken);
        if (plan.IsSystem)
        {
            return new RecordVisibility(recordType, true, [], [], [], type.HideRecordsWithoutKey);
        }

        var pairs = plan.PairKeys;
        var allow = plan.AllowingPolicies;
        var deny = plan.DenyingPolicies;
        var grants = _context.Set<EffectiveGrant>().AsNoTracking();
        var denied = pairs.Length == 0 || deny.Length == 0
            ? []
            : await grants.Where(g => pairs.Contains(g.PairKey) && deny.Contains(g.PolicyId)).Select(g => g.ItemId).Distinct().ToListAsync(cancellationToken);
        var allowed = pairs.Length == 0 || allow.Length == 0
            ? []
            : await grants.Where(g => pairs.Contains(g.PairKey) && allow.Contains(g.PolicyId)).Select(g => g.ItemId).Distinct().ToListAsync(cancellationToken);
        return new RecordVisibility(
            recordType,
            false,
            plan.Scopes.Select(s => new ScopeVisibility(s.ScopeId, s.Mode, s.FeatureHeld)).ToList(),
            allowed.Except(denied).ToList(),
            denied,
            type.HideRecordsWithoutKey);
    }
}
