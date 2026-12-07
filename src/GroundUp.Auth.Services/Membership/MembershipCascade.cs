using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;

namespace GroundUp.Auth.Services.Membership;

/// <summary>
/// Ends a membership and every membership below it (GU-105 design §5.4, G11): in one transaction the
/// rows are locked top down, set Inactive, and their role assignments removed; after the commit each
/// scope's access ends (<see cref="ScopeAccessRevoker"/>). The rules (who may, the last-admin guard)
/// are the caller's.
/// </summary>
public sealed class MembershipCascade
{
    private readonly IMembershipRepository _memberships;
    private readonly IUserRoleRepository _userRoles;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ScopeAccessRevoker _accessRevoker;

    /// <summary>Initializes a new instance of <see cref="MembershipCascade"/>.</summary>
    public MembershipCascade(
        IMembershipRepository memberships,
        IUserRoleRepository userRoles,
        IUnitOfWork unitOfWork,
        ScopeAccessRevoker accessRevoker)
    {
        _memberships = memberships;
        _userRoles = userRoles;
        _unitOfWork = unitOfWork;
        _accessRevoker = accessRevoker;
    }

    /// <summary>
    /// Ends <paramref name="top"/> and the memberships below it. Memberships already Inactive below it
    /// are left as they are (their assignments are removed all the same).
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

        IReadOnlyList<MembershipDto> ended = subtree.Data.Count == 0 ? [top] : subtree.Data;
        var removed = new List<(Guid ScopeId, List<UserRoleDto> Rows)>();
        OperationResult transaction;
        try
        {
            transaction = await RunAsync(ended, removed, cancellationToken);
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

    private Task<OperationResult> RunAsync(
        IReadOnlyList<MembershipDto> ended, List<(Guid ScopeId, List<UserRoleDto> Rows)> removed, CancellationToken cancellationToken)
        => _unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Top down, in the order an assignment's own membership lock would meet them (G11)
            await _memberships.LockAsync(ended.Select(m => m.Id).ToList(), ct);
            foreach (var membership in ended)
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

    /// <summary>Rolls the cascade's transaction back after a failed step.</summary>
    private sealed class CascadeAbortedException(OperationResult result) : Exception(result.Message)
    {
        public OperationResult Result { get; } = result;
    }
}