using System.Linq.Expressions;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Repositories.Scopes;

/// <summary>
/// Shared filters for the scoped auth rows (GU-105 design §4.3). Scope ids are unique across levels
/// (UUID v7, and <see cref="ScopeIds.System"/> for System), so a set of scope ids identifies scopes.
/// </summary>
public static class ScopedQueries
{
    /// <summary>The scope ids of a chain, current scope first.</summary>
    /// <param name="chain">The chain.</param>
    public static List<Guid> ScopeIdsOf(ScopeChain chain) => chain.Nodes.Select(n => n.Scope.ScopeId).ToList();

    /// <summary>The level ids on a chain strictly above the current scope's level.</summary>
    /// <param name="chain">The chain.</param>
    public static List<Guid> LevelIdsAbove(ScopeChain chain)
        => chain.Nodes.Select(n => n.Scope.LevelId).Where(id => id != chain.Scope.Scope.LevelId).Distinct().ToList();

    /// <summary>
    /// Roles visible at the chain's scope: owned on the chain, and assignable at the scope's level or
    /// below (a role assignable only at a level above, such as the System Admin seen from a tenant,
    /// is left out).
    /// </summary>
    /// <param name="chain">The chain.</param>
    public static Expression<Func<Role, bool>> RolesVisibleAt(ScopeChain chain)
    {
        var scopeIds = ScopeIdsOf(chain);
        var levelsAbove = LevelIdsAbove(chain);
        return r => scopeIds.Contains(r.OwnerScopeId) && !levelsAbove.Contains(r.AssignableLevelId);
    }

    /// <summary>Policies visible at the chain's scope: owned on the chain.</summary>
    /// <param name="chain">The chain.</param>
    public static Expression<Func<Policy, bool>> PoliciesVisibleAt(ScopeChain chain)
    {
        var scopeIds = ScopeIdsOf(chain);
        return p => scopeIds.Contains(p.OwnerScopeId);
    }

    /// <summary>
    /// Assignments held through an Active membership at the assignment's own scope: a pending or
    /// departed member's roles are stored but have no effect.
    /// </summary>
    /// <param name="assignments">The assignments.</param>
    /// <param name="memberships">The memberships table.</param>
    public static IQueryable<UserRole> HeldThroughActiveMembership(IQueryable<UserRole> assignments, IQueryable<Membership> memberships)
        => assignments.Where(ur => memberships.Any(m =>
            m.UserId == ur.UserId
            && m.LevelId == ur.LevelId
            && m.ScopeId == ur.ScopeId
            && m.Status == MembershipStatus.Active));
}
