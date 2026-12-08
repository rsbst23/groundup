using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Scopes;

/// <summary>
/// Default <see cref="IScopeLifecycleService"/> (GU-105 design §7). A system path: the creator's
/// grant of the level's Admin role is made on their behalf (source Provisioning), not checked against
/// their roles; who may create is <see cref="CanCreateUnderAsync"/>.
/// </summary>
internal sealed class ScopeLifecycleService : IScopeLifecycleService
{
    private readonly IScopeChainService _chains;
    private readonly IMembershipRepository _memberships;
    private readonly IRoleRepository _roles;
    private readonly IUserRepository _users;
    private readonly IPermissionService _permissions;
    private readonly IRoleGrantWriter _grants;
    private readonly IScopeCleanupRepository _cleanup;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ScopeAccessRevoker _accessRevoker;
    private readonly PermissionCacheVersions _cacheVersions;
    private readonly ILogger<ScopeLifecycleService> _logger;

    public ScopeLifecycleService(
        IScopeChainService chains,
        IMembershipRepository memberships,
        IRoleRepository roles,
        IUserRepository users,
        IPermissionService permissions,
        IRoleGrantWriter grants,
        IScopeCleanupRepository cleanup,
        IUnitOfWork unitOfWork,
        ScopeAccessRevoker accessRevoker,
        PermissionCacheVersions cacheVersions,
        ILogger<ScopeLifecycleService> logger)
    {
        _chains = chains;
        _memberships = memberships;
        _roles = roles;
        _users = users;
        _permissions = permissions;
        _grants = grants;
        _cleanup = cleanup;
        _unitOfWork = unitOfWork;
        _accessRevoker = accessRevoker;
        _cacheVersions = cacheVersions;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult> CanCreateUnderAsync(ScopeRef parent, Guid creatorUserId, CancellationToken cancellationToken = default)
    {
        if (creatorUserId == Guid.Empty)
        {
            return OperationResult.Unauthorized();
        }

        var chain = await _chains.GetChainAsync(parent, cancellationToken);
        if (chain is null)
        {
            return OperationResult.NotFound("Scope not found.");
        }

        if (chain.Scope.LevelKey == ScopeLevelKeys.System || await _permissions.IsSystemAdminAsync(creatorUserId, cancellationToken))
        {
            return OperationResult.Ok();
        }

        var membership = await _memberships.GetAsync(creatorUserId, parent, cancellationToken);
        return membership is { Success: true, Data.IsActive: true }
            ? OperationResult.Ok()
            : OperationResult.Forbidden($"Only a member of {chain.Scope.Name} can create something in it.");
    }

    /// <inheritdoc />
    public async Task<OperationResult> OnScopeCreatedAsync(ScopeRef scope, Guid creatorUserId, CancellationToken cancellationToken = default)
    {
        OperationResult<RoleGrantResult?>? granted = null;
        var transaction = await InTransactionAsync(
            async ct =>
            {
                granted = await GrantCreatorAsync(scope, creatorUserId, externalUserId: null, ct);
                return ToResult(granted);
            },
            cancellationToken);

        if (transaction is { Success: false } failed)
        {
            return failed;
        }

        if (granted?.Data is { } grant)
        {
            await _grants.PublishGrantedAsync(grant, cancellationToken);
        }

        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult> OnScopeDeletedAsync(ScopeRef scope, CancellationToken cancellationToken = default)
    {
        OperationResult<ScopeCleanupDto>? cleaned = null;
        var transaction = await InTransactionAsync(
            async ct =>
            {
                cleaned = await _cleanup.DeleteScopeAccessAsync(scope.ScopeId, ct);
                return ToResult(cleaned);
            },
            cancellationToken);

        if (transaction is { Success: false } failed)
        {
            return failed;
        }

        var removed = cleaned!.Data!;
        _chains.Evict(scope);
        _cacheVersions.Bump(scope.ScopeId);
        foreach (var group in removed.RemovedAssignments.GroupBy(a => (a.UserId, a.TenantId)))
        {
            await _accessRevoker.EndAccessAsync(group.Key.UserId, group.Key.TenantId, group.ToList(), cancellationToken);
        }

        _logger.LogInformation(
            "Access data of scope {ScopeId} removed: {Assignments} assignments, {Roles} roles, {Policies} policies",
            scope.ScopeId, removed.RemovedAssignments.Count, removed.RoleIds.Count, removed.PolicyIds.Count);
        return OperationResult.Ok();
    }

    /// <summary>
    /// The creator's membership at <paramref name="scope"/> and the level's Admin role, inside the
    /// caller's transaction; events wait for the caller (<see cref="IRoleGrantWriter.PublishGrantedAsync"/>).
    /// The data is null when nothing was granted (a System Admin outside the parent).
    /// </summary>
    /// <param name="scope">The new scope (already saved, so its chain resolves).</param>
    /// <param name="creatorUserId">The creator.</param>
    /// <param name="externalUserId">The creator's identity-provider subject for a Tenant-level membership; read from the user when null.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    internal async Task<OperationResult<RoleGrantResult?>> GrantCreatorAsync(
        ScopeRef scope, Guid creatorUserId, string? externalUserId, CancellationToken cancellationToken)
    {
        if (creatorUserId == Guid.Empty)
        {
            return OperationResult<RoleGrantResult?>.Unauthorized();
        }

        var chain = await _chains.GetChainAsync(scope, cancellationToken);
        if (chain is null)
        {
            return OperationResult<RoleGrantResult?>.NotFound("Scope not found.");
        }

        if (chain.Nodes.Count < 2)
        {
            return OperationResult<RoleGrantResult?>.BadRequest("System is not created.");
        }

        // The membership hangs under the creator's membership of the parent (none directly under System)
        var parent = chain.Nodes[1];
        Guid? parentMembershipId = null;
        if (parent.LevelKey != ScopeLevelKeys.System)
        {
            var parentMembership = await _memberships.GetAsync(creatorUserId, parent.Scope, cancellationToken);
            if (parentMembership is { Success: true, Data.IsActive: true })
            {
                parentMembershipId = parentMembership.Data.Id;
            }
            else if (await _permissions.IsSystemAdminAsync(creatorUserId, cancellationToken))
            {
                // Agreed with Rob: a System Admin can already enter and manage it
                return OperationResult<RoleGrantResult?>.Ok(null);
            }
            else
            {
                return OperationResult<RoleGrantResult?>.Forbidden($"Only a member of {parent.Name} can create something in it.");
            }
        }

        if (chain.Scope.LevelKey == ScopeLevelKeys.Tenant && externalUserId is null)
        {
            var user = await _users.GetByIdAsync(creatorUserId, cancellationToken);
            externalUserId = user.Data?.ExternalUserId;
        }

        var membership = await EnsureMembershipAsync(creatorUserId, scope, parentMembershipId, externalUserId, cancellationToken);
        if (!membership.Success)
        {
            return OperationResult<RoleGrantResult?>.Fail(membership.Message, membership.StatusCode, membership.ErrorCode);
        }

        var admin = await _roles.GetLevelAdminAsync(scope.LevelId, cancellationToken);
        if (!admin.Success || admin.Data is null)
        {
            return OperationResult<RoleGrantResult?>.Fail(
                $"The {chain.Scope.LevelKey} level has no built-in Admin role (the auth seeders create it on startup).", 500);
        }

        var grant = await _grants.GrantAtAsync(
            creatorUserId, admin.Data, scope, RoleAssignmentSource.Provisioning, deferEvents: true, cancellationToken);
        return grant.Success
            ? OperationResult<RoleGrantResult?>.Ok(grant.Data)
            : OperationResult<RoleGrantResult?>.Fail(grant.Message, grant.StatusCode, grant.ErrorCode);
    }

    /// <summary>An Active membership at the scope: added, reactivated, or the one already there.</summary>
    private async Task<OperationResult> EnsureMembershipAsync(
        Guid userId, ScopeRef scope, Guid? parentMembershipId, string? externalUserId, CancellationToken cancellationToken)
    {
        var existing = await _memberships.GetAsync(userId, scope, cancellationToken);
        if (existing is { Success: true, Data: not null })
        {
            return existing.Data.IsActive
                ? OperationResult.Ok()
                : await _memberships.SetStatusAsync(existing.Data.Id, MembershipStatus.Active, cancellationToken);
        }

        var added = await _memberships.AddAsync(
            new MembershipDto(Guid.Empty, userId, scope.LevelId, scope.ScopeId, parentMembershipId, externalUserId, MembershipStatus.Active),
            cancellationToken);
        return added.Success ? OperationResult.Ok() : OperationResult.Fail(added.Message, added.StatusCode, added.ErrorCode);
    }

    /// <summary>
    /// Runs <paramref name="step"/> in a unit-of-work transaction; a failed step rolls it back and is
    /// returned as the result.
    /// </summary>
    private async Task<OperationResult> InTransactionAsync(
        Func<CancellationToken, Task<OperationResult>> step, CancellationToken cancellationToken)
    {
        try
        {
            return await _unitOfWork.ExecuteInTransactionAsync(
                async ct =>
                {
                    var result = await step(ct);
                    if (!result.Success)
                    {
                        throw new AbortException(result);
                    }
                },
                cancellationToken);
        }
        catch (AbortException aborted)
        {
            return aborted.Result;
        }
    }

    private static OperationResult ToResult<T>(OperationResult<T> result)
        => result.Success ? OperationResult.Ok() : OperationResult.Fail(result.Message, result.StatusCode, result.ErrorCode, result.Errors);

    /// <summary>Rolls the transaction back with a business result.</summary>
    private sealed class AbortException(OperationResult result) : Exception(result.Message)
    {
        public OperationResult Result { get; } = result;
    }
}