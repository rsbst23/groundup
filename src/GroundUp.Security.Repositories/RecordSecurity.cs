using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using GroundUp.Security.Core;
using GroundUp.Security.Core.Configuration;

namespace GroundUp.Security.Repositories;

/// <summary>
/// What a secured repository needs to filter records (GU-40), in one scoped service so derived repositories take one
/// constructor argument: the setup, the access scope (system and as-user blocks), the modes and the access resolver.
/// </summary>
public sealed class RecordSecurity
{
    private readonly IRecordAccessResolver _resolver;
    private readonly IAccessModeProvider _modes;
    private readonly IScopeLevelRegistry _levels;

    /// <summary>Initializes a new instance of the <see cref="RecordSecurity"/> class.</summary>
    public RecordSecurity(
        SecurityOptions options,
        IRecordAccessResolver resolver,
        IAccessModeProvider modes,
        IRecordAccessScope accessScope,
        IScopeLevelRegistry levels)
    {
        Options = options;
        AccessScope = accessScope;
        _resolver = resolver;
        _modes = modes;
        _levels = levels;
    }

    /// <summary>The secured types and containers named at setup.</summary>
    public SecurityOptions Options { get; }

    /// <summary>The current system or as-user block.</summary>
    public IRecordAccessScope AccessScope { get; }

    private readonly Dictionary<(string ItemType, Guid Id), RecordAccessTag> _deleted = [];

    /// <summary>
    /// Keeps where a deleted record sat, for the rest of the request (GU-40): the event about its deletion is published
    /// after the record is gone, and is tagged from here.
    /// </summary>
    public void RememberDeleted(string itemType, Guid id, RecordAccessTag tag) => _deleted[(itemType, id)] = tag;

    /// <summary>Where a record deleted in this request sat, or null.</summary>
    public RecordAccessTag? DeletedPlace(string itemType, Guid id) => _deleted.GetValueOrDefault((itemType, id));

    /// <summary>
    /// The plan for <paramref name="permissionKey"/> on <paramref name="type"/>'s records of <paramref name="scopeIds"/>,
    /// for the current person (or <paramref name="userId"/>), without the Two-step lists. System access gives
    /// <see cref="RecordAccessPlan.System"/>; an unknown level gives a plan that shows nothing.
    /// </summary>
    public async Task<RecordAccessPlan> PlanAsync(
        SecuredType type,
        string permissionKey,
        IReadOnlyCollection<Guid> scopeIds,
        Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(scopeIds);
        if (userId is null && AccessScope.Current?.IsSystem == true)
        {
            return RecordAccessPlan.System;
        }

        var level = await _levels.GetAsync(type.ScopeLevelKey, cancellationToken);
        if (level is null)
        {
            return new RecordAccessPlan();
        }

        var scopes = scopeIds.Distinct().Select(id => new ScopeRef(level.Id, id)).ToList();
        var modes = new Dictionary<ScopeRef, AccessMode>();
        foreach (var scope in scopes)
        {
            modes[scope] = await _modes.GetModeAsync(type, scope, cancellationToken);
        }

        var restricted = scopes.Where(s => modes[s] != AccessMode.Off).ToList();
        var access = restricted.Count == 0
            ? RecordAccess.None([])
            : await _resolver.ResolveAsync(permissionKey, restricted, userId, cancellationToken);
        var decisions = scopes
            .Select(s => new ScopeDecision(s.ScopeId, modes[s], modes[s] == AccessMode.Off || access.For(s).FeatureHeld))
            .ToList();
        return new RecordAccessPlan
        {
            Scopes = decisions,
            PairKeys = access.Scopes.Where(s => s.FeatureHeld).SelectMany(s => s.PairKeys).Distinct().ToArray(),
            AllowingPolicies = access.AllowingPolicies.ToArray(),
            DenyingPolicies = access.DenyingPolicies.ToArray(),
        };
    }
}
