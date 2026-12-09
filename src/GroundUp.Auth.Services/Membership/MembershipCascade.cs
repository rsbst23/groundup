using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;

namespace GroundUp.Auth.Services.Membership;

/// <summary>
/// Ends a membership and the memberships below it that depend on it (GU-105 design §5.4, G11). What
/// depends on it is the membership rule of each level below (task 13): under <see cref="MembershipRule.Parent"/>
/// a membership ends with its parent; under <see cref="MembershipRule.AnyAncestor"/> it moves under the
/// person's nearest other Active membership above and stays, and ends only when none is left; under
/// <see cref="MembershipRule.None"/> it is detached and stays. In one transaction the rows are locked
/// top down, moved or set Inactive, and the ended ones lose their role assignments; after the commit
/// each ended scope's access ends (<see cref="ScopeAccessRevoker"/>). The rules (who may, the last-admin
/// guard) are the caller's.
/// </summary>
public sealed class MembershipCascade
{
    private readonly IMembershipRepository _memberships;
    private readonly IUserRoleRepository _userRoles;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ScopeAccessRevoker _accessRevoker;
    private readonly IScopeChainService _chains;
    private readonly IScopeLevelRegistry _levels;

    /// <summary>Initializes a new instance of <see cref="MembershipCascade"/>.</summary>
    public MembershipCascade(
        IMembershipRepository memberships,
        IUserRoleRepository userRoles,
        IUnitOfWork unitOfWork,
        ScopeAccessRevoker accessRevoker,
        IScopeChainService chains,
        IScopeLevelRegistry levels)
    {
        _memberships = memberships;
        _userRoles = userRoles;
        _unitOfWork = unitOfWork;
        _accessRevoker = accessRevoker;
        _chains = chains;
        _levels = levels;
    }

    /// <summary>
    /// Ends <paramref name="top"/> and the memberships below it that depend on it. Memberships already
    /// Inactive below it are left Inactive (their assignments are removed all the same).
    /// </summary>
    /// <param name="top">The membership being removed or left.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Success, or the failure that rolled the change back.</returns>
    public async Task<OperationResult> EndAsync(MembershipDto top, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(top);
        var subtree = await _memberships.GetSubtreeAsync(top.UserId, top.Id, cancellationToken);
        if (!subtree.Success || subtree.Data is null)
        {
            return OperationResult.Fail(subtree.Message, subtree.StatusCode, subtree.ErrorCode);
        }
        IReadOnlyList<MembershipDto> below = subtree.Data.Count == 0 ? [top] : subtree.Data;
        var plan = await PlanAsync(top, below, cancellationToken);
        if (!plan.Success || plan.Data is null)
        {
            return OperationResult.Fail(plan.Message, plan.StatusCode, plan.ErrorCode);
        }
        var removed = new List<(Guid ScopeId, List<UserRoleDto> Rows)>();
        OperationResult transaction;
        try
        {
            transaction = await RunAsync(top.UserId, plan.Data, removed, cancellationToken);
        }
        catch (CascadeAbortedException aborted)
        {
            return aborted.Result;
        }
        if (!transaction.Success)
        {
            return transaction;
        }
        foreach (var (scopeId, rows) in removed)
        {
            await _accessRevoker.EndAccessAsync(top.UserId, scopeId, rows, cancellationToken);
        }
        return OperationResult.Ok();
    }

    /// <summary>
    /// Decides, top down, which memberships end and which move. A membership whose parent stays is
    /// untouched (it is not listed). The new parents found outside the subtree are locked first.
    /// </summary>
    private async Task<OperationResult<CascadePlan>> PlanAsync(
        MembershipDto top, IReadOnlyList<MembershipDto> subtree, CancellationToken cancellationToken)
    {
        var ended = new List<MembershipDto> { top };
        var endedIds = new HashSet<Guid> { top.Id };
        var moves = new List<(MembershipDto Membership, Guid? NewParentId)>();
        Dictionary<(Guid LevelId, Guid ScopeId), MembershipDto>? byScope = null;
        var subtreeIds = subtree.Select(m => m.Id).ToHashSet();
        var outsideParents = new List<(Guid Id, int Depth)>();
        foreach (var membership in subtree.Where(m => m.Id != top.Id))
        {
            if (membership.ParentMembershipId is not { } parentId || !endedIds.Contains(parentId))
            {
                continue;
            }
            var level = await _levels.GetAsync(membership.LevelId, cancellationToken);
            var rule = level?.MembershipRule ?? MembershipRule.AnyAncestor;
            if (rule == MembershipRule.None)
            {
                moves.Add((membership, null));
                continue;
            }
            if (rule == MembershipRule.AnyAncestor)
            {
                if (byScope is null)
                {
                    var all = await _memberships.GetForUserAsync(top.UserId, cancellationToken: cancellationToken);
                    if (!all.Success || all.Data is null)
                    {
                        return OperationResult<CascadePlan>.Fail(all.Message, all.StatusCode, all.ErrorCode);
                    }
                    byScope = all.Data.ToDictionary(m => (m.LevelId, m.ScopeId));
                }
                var chain = await _chains.GetChainAsync(new ScopeRef(membership.LevelId, membership.ScopeId), cancellationToken);
                var nearest = chain?.Nodes.Skip(1)
                    .Select((node, index) => (Node: node, Depth: chain.Nodes.Count - 2 - index))
                    .Select(n => (Membership: byScope.GetValueOrDefault((n.Node.Scope.LevelId, n.Node.Scope.ScopeId)), n.Depth))
                    .FirstOrDefault(n => n.Membership is { Status: MembershipStatus.Active } m && !endedIds.Contains(m.Id));
                if (nearest?.Membership is { } newParent)
                {
                    moves.Add((membership, newParent.Id));
                    if (!subtreeIds.Contains(newParent.Id))
                    {
                        outsideParents.Add((newParent.Id, nearest.Value.Depth));
                    }
                    continue;
                }
            }
            ended.Add(membership);
            endedIds.Add(membership.Id);
        }
        // Lock order: the new parents above first (nearest System first), then the subtree top down (G11)
        var lockOrder = outsideParents
            .DistinctBy(p => p.Id)
            .OrderBy(p => p.Depth)
            .Select(p => p.Id)
            .Concat(subtree.Select(m => m.Id))
            .Distinct()
            .ToList();
        return OperationResult<CascadePlan>.Ok(new CascadePlan(
            ended, moves, outsideParents.Select(p => p.Id).Distinct().ToList(), lockOrder));
    }

    private Task<OperationResult> RunAsync(
        Guid userId, CascadePlan plan, List<(Guid ScopeId, List<UserRoleDto> Rows)> removed, CancellationToken cancellationToken)
        => _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await _memberships.LockAsync(plan.LockOrder, ct);
            // A new parent outside the subtree may have ended since the plan was made
            if (plan.OutsideParentIds.Count > 0)
            {
                var current = await _memberships.GetForUserAsync(userId, cancellationToken: ct);
                var active = current is { Success: true, Data: not null }
                    ? current.Data.Where(m => m.Status == MembershipStatus.Active).Select(m => m.Id).ToHashSet()
                    : [];
                if (!plan.OutsideParentIds.All(active.Contains))
                {
                    throw new CascadeAbortedException(OperationResult.Fail(
                        "The person's memberships changed while this was running. Try again.", 409, ErrorCodes.Conflict));
                }
            }
            foreach (var (membership, newParentId) in plan.Moves)
            {
                var moved = await _memberships.SetParentAsync(membership.Id, newParentId, ct);
                if (!moved.Success)
                {
                    throw new CascadeAbortedException(moved);
                }
            }
            foreach (var membership in plan.Ended)
            {
                if (membership.Status != MembershipStatus.Inactive)
                {
                    var status = await _memberships.SetStatusAsync(membership.Id, MembershipStatus.Inactive, ct);
                    if (!status.Success)
                    {
                        throw new CascadeAbortedException(status);
                    }
                }
                var rows = await _userRoles.RemoveAssignmentsAsync(membership.UserId, roleId: null, membership.ScopeId, source: null, ct);
                if (!rows.Success || rows.Data is null)
                {
                    throw new CascadeAbortedException(OperationResult.Fail(rows.Message, rows.StatusCode, rows.ErrorCode));
                }
                removed.Add((membership.ScopeId, rows.Data));
            }
        }, cancellationToken);

    /// <summary>What the cascade ends and moves, and the rows it locks in order.</summary>
    private sealed record CascadePlan(
        IReadOnlyList<MembershipDto> Ended,
        IReadOnlyList<(MembershipDto Membership, Guid? NewParentId)> Moves,
        IReadOnlyList<Guid> OutsideParentIds,
        IReadOnlyList<Guid> LockOrder);

    /// <summary>Rolls the cascade's transaction back after a failed step.</summary>
    private sealed class CascadeAbortedException(OperationResult result) : Exception(result.Message)
    {
        public OperationResult Result { get; } = result;
    }
}
