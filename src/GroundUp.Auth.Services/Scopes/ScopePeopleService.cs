using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Scopes;

/// <inheritdoc cref="IScopePeopleService" />
public sealed class ScopePeopleService : IScopePeopleService
{
    private readonly ICurrentUser _currentUser;
    private readonly IScopeChainService _chains;
    private readonly IScopeLevelRegistry _levels;
    private readonly IMembershipRepository _memberships;
    private readonly ScopeEntryRule _entryRule;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScopePeopleService"/> class.
    /// </summary>
    /// <param name="currentUser">The signed-in user.</param>
    /// <param name="chains">The scope chains.</param>
    /// <param name="levels">The registered levels.</param>
    /// <param name="memberships">The membership repository.</param>
    /// <param name="permissions">The permission service (for the entry rule).</param>
    public ScopePeopleService(
        ICurrentUser currentUser,
        IScopeChainService chains,
        IScopeLevelRegistry levels,
        IMembershipRepository memberships,
        IPermissionService permissions)
    {
        _currentUser = currentUser;
        _chains = chains;
        _levels = levels;
        _memberships = memberships;
        _entryRule = new ScopeEntryRule(permissions, memberships);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<ScopePersonDto>>> ListAsync(
        ScopeRef scope, FilterParams filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var allowed = await CheckAsync(scope, cancellationToken);
        return allowed.Success
            ? await _memberships.ListPeopleAtAsync(scope, filter, null, cancellationToken)
            : allowed.AsFailure<PaginatedData<ScopePersonDto>>();
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<ScopePersonDto>>> ListAsync(
        string levelKey, Guid scopeId, FilterParams filter, CancellationToken cancellationToken = default)
    {
        if (_currentUser.UserId == Guid.Empty)
        {
            return OperationResult<PaginatedData<ScopePersonDto>>.Unauthorized();
        }

        var level = string.IsNullOrWhiteSpace(levelKey) ? null : await _levels.GetAsync(levelKey.Trim(), cancellationToken);
        return level is null
            ? OperationResult<PaginatedData<ScopePersonDto>>.Fail("Scope not found.", 404, AuthErrorCodes.ScopeNotFound)
            : await ListAsync(new ScopeRef(level.Id, scopeId), filter, cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<ScopePersonDto?>> FindAsync(
        ScopeRef scope, Guid userId, CancellationToken cancellationToken = default)
    {
        var allowed = await CheckAsync(scope, cancellationToken);
        if (!allowed.Success)
        {
            return allowed.AsFailure<ScopePersonDto?>();
        }

        if (userId == Guid.Empty)
        {
            return OperationResult<ScopePersonDto?>.Ok(null);
        }

        var page = await _memberships.ListPeopleAtAsync(scope, new FilterParams { PageSize = 1 }, userId, cancellationToken);
        return page.Success
            ? OperationResult<ScopePersonDto?>.Ok(page.Data?.Items.FirstOrDefault())
            : page.AsFailure<ScopePersonDto?>();
    }

    /// <summary>A signed-in caller who may enter the scope; a scope that does not exist answers the same 404.</summary>
    private async Task<OperationResult> CheckAsync(ScopeRef scope, CancellationToken cancellationToken)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult.Unauthorized();
        }

        var chain = scope.ScopeId == Guid.Empty ? null : await _chains.GetChainAsync(scope, cancellationToken);
        return chain is not null && await _entryRule.CanEnterAsync(userId, chain, cancellationToken)
            ? OperationResult.Ok()
            : OperationResult.Fail("Scope not found.", 404, AuthErrorCodes.ScopeNotFound);
    }
}
