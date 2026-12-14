using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core;
using GroundUp.Core.Results;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Repositories;

/// <summary>
/// <see cref="IScopeCleanupRepository"/> over EF Core (GU-105). Database-agnostic: the membership
/// subtree comes from <see cref="IMembershipTreeQuery"/>, in the data project.
/// </summary>
public sealed class ScopeCleanupRepository : IScopeCleanupRepository
{
    private readonly DbContext _context;
    private readonly IMembershipTreeQuery _tree;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScopeCleanupRepository"/> class.
    /// </summary>
    /// <param name="context">The auth database context.</param>
    /// <param name="tree">The membership subtree query.</param>
    public ScopeCleanupRepository(DbContext context, IMembershipTreeQuery tree)
    {
        _context = context;
        _tree = tree;
    }

    /// <inheritdoc />
    public async Task<OperationResult<ScopeCleanupDto>> DeleteScopeAccessAsync(Guid scopeId, CancellationToken cancellationToken = default)
    {
        // 1. What the scope owns, and whether anything outside it still uses it (nothing is deleted then)
        var roleIds = await _context.Set<Role>().Where(r => r.OwnerScopeId == scopeId).Select(r => r.Id).ToListAsync(cancellationToken);
        var policyIds = await _context.Set<Policy>().Where(p => p.OwnerScopeId == scopeId).Select(p => p.Id).ToListAsync(cancellationToken);

        var inUse = await FindUsesOutsideAsync(scopeId, roleIds, policyIds, cancellationToken);
        if (inUse.Count > 0)
        {
            return OperationResult<ScopeCleanupDto>.Fail(
                "The scope's roles or policies are still used elsewhere. Remove those uses first.",
                409, ErrorCodes.Conflict, inUse);
        }

        // 2. Memberships at the scope and every one below them, deepest first (the parent link restricts)
        var tops = await _context.Set<Membership>()
            .Where(m => m.ScopeId == scopeId)
            .Select(m => new { m.Id, m.UserId })
            .ToListAsync(cancellationToken);
        var ordered = new List<Guid>();
        foreach (var top in tops)
        {
            ordered.AddRange(await _tree.GetSubtreeIdsAsync(top.UserId, top.Id, cancellationToken));
        }

        var memberships = await _context.Set<Membership>()
            .Where(m => ordered.Contains(m.Id))
            .Select(m => new { m.Id, m.UserId, m.ScopeId })
            .ToListAsync(cancellationToken);

        // 3. The assignments held through them, and any left at the scope itself
        var pairs = memberships.Select(m => (m.UserId, m.ScopeId)).ToHashSet();
        var userIds = pairs.Select(p => p.UserId).Distinct().ToList();
        var scopeIds = pairs.Select(p => p.ScopeId).Append(scopeId).Distinct().ToList();
        var candidates = await _context.Set<UserRole>()
            .Include(ur => ur.Role)
            .Where(ur => ur.ScopeId == scopeId || (userIds.Contains(ur.UserId) && scopeIds.Contains(ur.ScopeId)))
            .ToListAsync(cancellationToken);
        var assignments = candidates
            .Where(ur => ur.ScopeId == scopeId || pairs.Contains((ur.UserId, ur.ScopeId)))
            .ToList();
        var removed = assignments
            .Select(ur => new UserRoleDto(ur.Id, ur.UserId, ur.RoleId, ur.ScopeId, ur.Role.Name, ur.Source))
            .ToList();
        _context.Set<UserRole>().RemoveRange(assignments);
        await _context.SaveChangesAsync(cancellationToken);

        var depth = ordered.Select((id, index) => (id, index)).ToDictionary(x => x.id, x => x.index);
        foreach (var id in memberships.OrderByDescending(m => depth[m.Id]).Select(m => m.Id))
        {
            await _context.Set<Membership>().Where(m => m.Id == id).ExecuteDeleteAsync(cancellationToken);
        }

        // 4. The implicit roles of the scope and of its children (their parent is going)
        await _context.Set<ScopeImplicitRole>()
            .Where(i => i.ScopeId == scopeId || i.ParentScopeId == scopeId)
            .ExecuteDeleteAsync(cancellationToken);

        // 5. The scope's own roles and policies (their policy links and permissions go with them). A
        //    tenant being deleted may still name one of its roles as its default role
        await _context.Set<Tenant>()
            .IgnoreQueryFilters()
            .Where(t => t.Id == scopeId && t.DefaultRoleId != null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.DefaultRoleId, (Guid?)null), cancellationToken);
        await _context.Set<RolePolicy>()
            .Where(rp => roleIds.Contains(rp.RoleId) || policyIds.Contains(rp.PolicyId))
            .ExecuteDeleteAsync(cancellationToken);
        await _context.Set<Role>().Where(r => roleIds.Contains(r.Id)).ExecuteDeleteAsync(cancellationToken);
        await _context.Set<PolicyPermission>().Where(pp => policyIds.Contains(pp.PolicyId)).ExecuteDeleteAsync(cancellationToken);
        await _context.Set<Policy>().Where(p => policyIds.Contains(p.Id)).ExecuteDeleteAsync(cancellationToken);

        return OperationResult<ScopeCleanupDto>.Ok(new ScopeCleanupDto(removed, roleIds, policyIds));
    }

    /// <summary>
    /// What outside the scope uses its roles or policies: assignments at other scopes, invitations and
    /// join links (deleted ones too, which the foreign keys still see), other tenants' default roles,
    /// and roles owned elsewhere that hold its policies.
    /// </summary>
    private async Task<List<string>> FindUsesOutsideAsync(
        Guid scopeId, List<Guid> roleIds, List<Guid> policyIds, CancellationToken cancellationToken)
    {
        var uses = new List<string>();
        if (roleIds.Count > 0)
        {
            if (await _context.Set<UserRole>().AnyAsync(ur => roleIds.Contains(ur.RoleId) && ur.ScopeId != scopeId, cancellationToken))
            {
                uses.Add("A role of this scope is assigned in another scope.");
            }

            if (await _context.Set<Invitation>().IgnoreQueryFilters().AnyAsync(i => roleIds.Contains(i.RoleId), cancellationToken))
            {
                uses.Add("An invitation offers a role of this scope.");
            }

            if (await _context.Set<JoinLink>().IgnoreQueryFilters().AnyAsync(j => roleIds.Contains(j.RoleId), cancellationToken))
            {
                uses.Add("A join link offers a role of this scope.");
            }

            if (await _context.Set<Tenant>().IgnoreQueryFilters()
                    .AnyAsync(t => t.Id != scopeId && t.DefaultRoleId != null && roleIds.Contains(t.DefaultRoleId.Value), cancellationToken))
            {
                uses.Add("Another organization's default role is a role of this scope.");
            }

            if (await _context.Set<ScopeImplicitRole>()
                    .AnyAsync(i => roleIds.Contains(i.RoleId) && i.ScopeId != scopeId && i.ParentScopeId != scopeId, cancellationToken))
            {
                uses.Add("A role of this scope is the members' role of another scope.");
            }
        }

        if (policyIds.Count > 0
            && await _context.Set<RolePolicy>().AnyAsync(rp => policyIds.Contains(rp.PolicyId) && !roleIds.Contains(rp.RoleId), cancellationToken))
        {
            uses.Add("A role of another scope uses a policy of this scope.");
        }

        return uses;
    }
}
