using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Enums;
using GroundUp.Core.Models;
using GroundUp.Core.Scopes;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Settings;

/// <summary>
/// Enforcing <see cref="ISettingsAuthorizer"/> (GU-91 design §2). For a scope S:
/// <list type="number">
///   <item>Writes only: while setup is incomplete, an allowlisted key at System is allowed without a
///   user (the setup wizard runs before any user exists).</item>
///   <item>No signed-in user: refused (<see cref="SettingsAuthorizationResult.Unauthenticated"/>).</item>
///   <item>Writes and deletes: S must be the request's scope or below it; a scope above is read-only
///   for everyone, System Admins included (open that scope to change it).</item>
///   <item>System Admin: allowed.</item>
///   <item>At S: <c>settings.manage</c> (reads: <c>settings.read</c> or <c>settings.manage</c>), with
///   the roles S inherits. A Deny there refuses, even with a right held above.</item>
///   <item>Above S, nearest first: <c>settings.manage-below</c> (reads: <c>settings.read-below</c> or
///   <c>settings.manage-below</c>) allowed at an ancestor allows; denied there refuses.</item>
/// </list>
/// The class never logs a setting value.
/// </summary>
public sealed class SettingsAuthorizer : ISettingsAuthorizer
{
    private static readonly string[] ReadHere = [PermissionKeysAuth.SettingsRead, PermissionKeysAuth.SettingsManage];
    private static readonly string[] ReadBelow = [PermissionKeysAuth.SettingsReadBelow, PermissionKeysAuth.SettingsManageBelow];
    private static readonly string[] ManageHere = [PermissionKeysAuth.SettingsManage];
    private static readonly string[] ManageBelow = [PermissionKeysAuth.SettingsManageBelow];
    private static readonly string[] SeeChildren =
        [PermissionKeysAuth.SettingsReadBelow, PermissionKeysAuth.SettingsManageBelow, PermissionKeysAuth.ScopesManageBelow];

    private readonly ICurrentUser _currentUser;
    private readonly IPermissionService _permissionService;
    private readonly IScopeChainService _chains;
    private readonly ICurrentScope _currentScope;
    private readonly IBootstrapStateService? _bootstrapState;
    private readonly ILogger<SettingsAuthorizer> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="SettingsAuthorizer"/>.
    /// </summary>
    /// <param name="currentUser">The signed-in user.</param>
    /// <param name="permissionService">Permission decisions at a scope.</param>
    /// <param name="chains">Scope chains.</param>
    /// <param name="currentScope">The request's scope.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="bootstrapState">Setup state, for the setup exception; optional.</param>
    public SettingsAuthorizer(
        ICurrentUser currentUser,
        IPermissionService permissionService,
        IScopeChainService chains,
        ICurrentScope currentScope,
        ILogger<SettingsAuthorizer> logger,
        IBootstrapStateService? bootstrapState = null)
    {
        _currentUser = currentUser;
        _permissionService = permissionService;
        _chains = chains;
        _currentScope = currentScope;
        _logger = logger;
        _bootstrapState = bootstrapState;
    }

    /// <inheritdoc />
    public Task<SettingsAuthorizationResult> AuthorizeWriteAsync(
        string key, Guid levelId, string? levelKey, Guid scopeId,
        CancellationToken cancellationToken = default)
        => AuthorizeAsync("write", key, levelId, levelKey, scopeId, allowSetupException: true, cancellationToken);

    /// <inheritdoc />
    public Task<SettingsAuthorizationResult> AuthorizeDeleteAsync(
        string key, Guid levelId, string? levelKey, Guid scopeId,
        CancellationToken cancellationToken = default)
        => AuthorizeAsync("delete", key, levelId, levelKey, scopeId, allowSetupException: false, cancellationToken);

    /// <inheritdoc />
    public Task<bool> CanReadAsync(ScopeRef scope, CancellationToken cancellationToken = default)
        => IsAllowedAsync(_currentUser.UserId, scope, ReadHere, ReadBelow, belowRequestScope: false, cancellationToken);

    /// <inheritdoc />
    public Task<bool> CanManageAsync(ScopeRef scope, CancellationToken cancellationToken = default)
        => IsAllowedAsync(_currentUser.UserId, scope, ManageHere, ManageBelow, belowRequestScope: true, cancellationToken);

    /// <inheritdoc />
    public async Task<bool> SeesAllChildrenAsync(ScopeRef parent, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return false;
        }

        if (await _permissionService.IsSystemAdminAsync(userId, cancellationToken))
        {
            return true;
        }

        // A "below" right at the parent or above covers its children
        if (await _chains.GetChainAsync(parent, cancellationToken) is not { } chain)
        {
            return false;
        }

        foreach (var node in chain.Nodes)
        {
            foreach (var key in SeeChildren)
            {
                if (await DecideAsync(userId, key, node.Scope, cancellationToken) == EffectiveDecision.Allowed)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private async Task<SettingsAuthorizationResult> AuthorizeAsync(
        string action, string key, Guid levelId, string? levelKey, Guid scopeId,
        bool allowSetupException, CancellationToken cancellationToken)
    {
        // 1. Setup exception: allowlisted key, System level, setup not complete. No user needed.
        if (allowSetupException
            && levelKey == ScopeLevelKeys.System
            && scopeId == ScopeIds.System
            && SettingsSetupAllowlist.Contains(key)
            && !await IsSetupCompleteAsync(cancellationToken))
        {
            return SettingsAuthorizationResult.Allowed;
        }

        // 2. Signed-in user required
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return SettingsAuthorizationResult.Unauthenticated;
        }

        if (await IsAllowedAsync(userId, new ScopeRef(levelId, scopeId), ManageHere, ManageBelow, belowRequestScope: true, cancellationToken))
        {
            return SettingsAuthorizationResult.Allowed;
        }

        _logger.LogWarning(
            "Settings {Action} denied for user {UserId} on key {SettingKey} at level {LevelKey} (scope {ScopeId})",
            action, userId, key, levelKey, scopeId);
        return SettingsAuthorizationResult.Forbidden;
    }

    /// <summary>The rule of the class summary for one scope.</summary>
    private async Task<bool> IsAllowedAsync(
        Guid userId, ScopeRef scope, string[] keysHere, string[] keysBelow, bool belowRequestScope,
        CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty || await _chains.GetChainAsync(scope, cancellationToken) is not { } chain)
        {
            return false;
        }

        // Read-only above the request's scope (design §2.4): the request's scope is S or an ancestor
        if (belowRequestScope && !await IsAtOrBelowRequestScopeAsync(chain, cancellationToken))
        {
            return false;
        }

        if (await _permissionService.IsSystemAdminAsync(userId, cancellationToken))
        {
            return true;
        }

        // At S: a Deny refuses, whatever is held above
        var here = await DecideAnyAsync(userId, keysHere, chain.Scope.Scope, cancellationToken);
        if (here != EffectiveDecision.NotGranted)
        {
            return here == EffectiveDecision.Allowed;
        }

        // Above S, nearest first
        foreach (var ancestor in chain.Nodes.Skip(1))
        {
            var above = await DecideAnyAsync(userId, keysBelow, ancestor.Scope, cancellationToken);
            if (above != EffectiveDecision.NotGranted)
            {
                return above == EffectiveDecision.Allowed;
            }
        }

        return false;
    }

    /// <summary>Denied when any key is denied at the scope, else allowed when any is allowed, else not granted.</summary>
    private async Task<EffectiveDecision> DecideAnyAsync(Guid userId, string[] keys, ScopeRef scope, CancellationToken cancellationToken)
    {
        var allowed = false;
        foreach (var key in keys)
        {
            switch (await DecideAsync(userId, key, scope, cancellationToken))
            {
                case EffectiveDecision.Denied:
                    return EffectiveDecision.Denied;
                case EffectiveDecision.Allowed:
                    allowed = true;
                    break;
            }
        }

        return allowed ? EffectiveDecision.Allowed : EffectiveDecision.NotGranted;
    }

    private Task<EffectiveDecision> DecideAsync(Guid userId, string key, ScopeRef scope, CancellationToken cancellationToken)
        => _permissionService.GetDecisionAtScopeAsync(userId, key, scope, cancellationToken);

    private async Task<bool> IsAtOrBelowRequestScopeAsync(ScopeChain chain, CancellationToken cancellationToken)
        => await _currentScope.GetAsync(cancellationToken) is { } requestScope
           && chain.Nodes.Any(n => n.Scope == requestScope);

    private async Task<bool> IsSetupCompleteAsync(CancellationToken cancellationToken)
    {
        if (_bootstrapState is null)
        {
            return true;
        }

        try
        {
            return await _bootstrapState.IsCompleteAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Cannot tell: treat setup as complete so the normal rules apply (fail closed).
            _logger.LogWarning(ex, "Could not read the bootstrap state; the setup exception for settings is not applied.");
            return true;
        }
    }
}
