using System.Linq.Expressions;
using GroundUp.Core.Entities;
using GroundUp.Core.Security;
using GroundUp.Security.Core.Configuration;
using GroundUp.Security.Core.Entities;

namespace GroundUp.Security.Repositories;

/// <summary>
/// Builds the record filter of a secured type for a <see cref="RecordAccessPlan"/> (GU-40, Requirement 4, design E7,
/// E8, P2), as one expression EF translates:
/// <code>
/// (scope in Off scopes)
/// or (scope in Implied scopes with the feature and (key is null or not denied(key)))
/// or (scope in Explicit scopes with the feature and ((key is null, unless hidden) or (allowed(key) and not denied(key))))
/// </code>
/// With the plan's item lists (Two-step), allowed and denied are <c>key = ANY(list)</c>; without them (Exists), they
/// look the key up in the effective grants with the person's pair keys and the allowing or denying policies.
/// </summary>
public static class RecordAccessFilter
{
    /// <summary>The filter for <paramref name="plan"/>.</summary>
    /// <param name="type">The secured type.</param>
    /// <param name="plan">The resolved access.</param>
    /// <param name="effectiveGrants">The context's effective grants (for Exists).</param>
    public static Expression<Func<TEntity, bool>> For<TEntity>(
        SecuredType<TEntity> type, RecordAccessPlan plan, IQueryable<EffectiveGrant> effectiveGrants)
        where TEntity : BaseEntity, ITenantEntity
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(effectiveGrants);
        var entity = Expression.Parameter(typeof(TEntity), "record");
        if (plan.IsSystem)
        {
            return Expression.Lambda<Func<TEntity, bool>>(Expression.Constant(true), entity);
        }

        var scope = ExpressionRebinder.Inline(type.Scope, entity);
        var key = ExpressionRebinder.Inline(type.AccessKey, entity);
        var keyIsNull = Expression.Equal(key, Expression.Constant(null, typeof(Guid?)));
        var allowed = Allowed(plan, effectiveGrants, key);
        var denied = Denied(plan, effectiveGrants, key);

        var terms = new List<Expression>();
        var off = ScopesWhere(plan, s => s.Mode == AccessMode.Off);
        if (off.Length > 0)
        {
            terms.Add(InScopes(off, scope));
        }

        var implied = ScopesWhere(plan, s => s.Mode == AccessMode.Implied && s.FeatureHeld);
        if (implied.Length > 0)
        {
            terms.Add(Expression.AndAlso(InScopes(implied, scope), Expression.OrElse(keyIsNull, Expression.Not(denied))));
        }

        var @explicit = ScopesWhere(plan, s => s.Mode == AccessMode.Explicit && s.FeatureHeld);
        if (@explicit.Length > 0)
        {
            // With Two-step the visible list already leaves the denied items out
            Expression granted = plan.VisibleItems is null ? Expression.AndAlso(allowed, Expression.Not(denied)) : allowed;
            var keyed = type.HideRecordsWithoutKey ? granted : Expression.OrElse(keyIsNull, granted);
            terms.Add(Expression.AndAlso(InScopes(@explicit, scope), keyed));
        }

        var body = terms.Count == 0 ? Expression.Constant(false) : terms.Aggregate(Expression.OrElse);
        return Expression.Lambda<Func<TEntity, bool>>(body, entity);
    }

    /// <summary>Whether the person may do the plan's permission to the item <paramref name="itemId"/>, for one scope (a target container).</summary>
    public static Expression<Func<EffectiveGrant, bool>> AllowingRowOf(RecordAccessPlan plan, Guid itemId)
    {
        var pairs = plan.PairKeys;
        var allow = plan.AllowingPolicies;
        return g => g.ItemId == itemId && pairs.Contains(g.PairKey) && allow.Contains(g.PolicyId);
    }

    /// <summary>Whether the person is denied the plan's permission on the item <paramref name="itemId"/>.</summary>
    public static Expression<Func<EffectiveGrant, bool>> DenyingRowOf(RecordAccessPlan plan, Guid itemId)
    {
        var pairs = plan.PairKeys;
        var deny = plan.DenyingPolicies;
        return g => g.ItemId == itemId && pairs.Contains(g.PairKey) && deny.Contains(g.PolicyId);
    }

    private static Guid[] ScopesWhere(RecordAccessPlan plan, Func<ScopeDecision, bool> which) =>
        plan.Scopes.Where(which).Select(s => s.ScopeId).Distinct().ToArray();

    private static Expression InScopes(Guid[] scopeIds, Expression scope)
    {
        Expression<Func<Guid, bool>> inScopes = s => scopeIds.Contains(s);
        return ExpressionRebinder.Inline(inScopes, scope);
    }

    private static Expression Allowed(RecordAccessPlan plan, IQueryable<EffectiveGrant> grants, Expression key)
    {
        if (plan.VisibleItems is { } visible)
        {
            Expression<Func<Guid?, bool>> inList = k => visible.Contains(k!.Value);
            return ExpressionRebinder.Inline(inList, key);
        }

        var pairs = plan.PairKeys;
        var allow = plan.AllowingPolicies;
        Expression<Func<Guid?, bool>> exists = k => grants.Any(g => g.ItemId == k && pairs.Contains(g.PairKey) && allow.Contains(g.PolicyId));
        return ExpressionRebinder.Inline(exists, key);
    }

    private static Expression Denied(RecordAccessPlan plan, IQueryable<EffectiveGrant> grants, Expression key)
    {
        if (plan.DeniedItems is { } denied)
        {
            Expression<Func<Guid?, bool>> inList = k => denied.Contains(k!.Value);
            return ExpressionRebinder.Inline(inList, key);
        }

        var pairs = plan.PairKeys;
        var deny = plan.DenyingPolicies;
        Expression<Func<Guid?, bool>> exists = k => grants.Any(g => g.ItemId == k && pairs.Contains(g.PairKey) && deny.Contains(g.PolicyId));
        return ExpressionRebinder.Inline(exists, key);
    }
}
