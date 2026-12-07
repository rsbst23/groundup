using System.Security.Claims;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Membership;
using GroundUp.Auth.Services.Session;
using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;

namespace GroundUp.Auth.Services.Token;

/// <summary>
/// Manages authentication session operations including tenant selection and token refresh.
/// Orchestrates between user-tenant membership queries and token generation to provide
/// a complete session lifecycle for authenticated users.
/// </summary>
public sealed class AuthSessionService : IAuthSessionService
{
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly ITokenService _tokenService;
    private readonly ISessionPolicyProvider _sessionPolicyProvider;
    private readonly IUserRepository _userRepository;
    private readonly IScopeLevelRegistry _levels;
    private readonly IScopeChainService _chains;
    private readonly IReadOnlyDictionary<string, IScopeHierarchy> _hierarchies;
    private readonly IMembershipRepository _memberships;
    private readonly IPermissionService _permissions;

    /// <summary>
    /// Initializes a new instance of the <see cref="AuthSessionService"/> class.
    /// </summary>
    /// <param name="userTenantRepository">Repository for querying user-tenant memberships.</param>
    /// <param name="tenantRepository">Repository for querying tenant details.</param>
    /// <param name="tokenService">Service for generating JWT tokens.</param>
    /// <param name="sessionPolicyProvider">Resolves the effective absolute session lifetime.</param>
    /// <param name="userRepository">Resolves a GroundUp user from an identity-provider subject.</param>
    /// <param name="levels">The scope levels (GU-105).</param>
    /// <param name="chains">Resolves a scope's chain up to System.</param>
    /// <param name="hierarchies">The registered scope hierarchies, used to list a parent's children.</param>
    /// <param name="memberships">Memberships at any scope (who may enter a scope, GU-105 design §6).</param>
    /// <param name="permissions">System Admin, roles counted at a scope, and the right to manage below.</param>
    public AuthSessionService(
        IUserTenantRepository userTenantRepository,
        ITenantRepository tenantRepository,
        ITokenService tokenService,
        ISessionPolicyProvider sessionPolicyProvider,
        IUserRepository userRepository,
        IScopeLevelRegistry levels,
        IScopeChainService chains,
        IEnumerable<IScopeHierarchy> hierarchies,
        IMembershipRepository memberships,
        IPermissionService permissions)
    {
        _memberships = memberships;
        _permissions = permissions;
        _userTenantRepository = userTenantRepository;
        _tenantRepository = tenantRepository;
        _tokenService = tokenService;
        _sessionPolicyProvider = sessionPolicyProvider;
        _userRepository = userRepository;
        _levels = levels;
        _chains = chains;
        _hierarchies = ScopeChainService.SelectHierarchies(hierarchies);
    }

    /// <inheritdoc />
    public async Task<OperationResult<SetTenantResponseDto>> SetTenantForExternalUserAsync(
        string externalUserId, Guid? tenantId, CancellationToken cancellationToken = default)
    {
        var userResult = await _userRepository.GetByExternalUserIdAsync(externalUserId, cancellationToken);
        if (!userResult.Success || userResult.Data is null)
        {
            return OperationResult<SetTenantResponseDto>.Fail("User not found.", 404, ErrorCodes.UserNotFound);
        }

        // First issuance from an identity-provider token: no original auth_time, so it becomes now
        return await SetTenantAsync(userResult.Data.Id, tenantId, originalAuthTime: null);
    }

    /// <inheritdoc />
    public async Task<OperationResult<string>> IssueTenantlessSessionAsync(Guid userId, DateTimeOffset? originalAuthTime = null)
    {
        // A tenantless session is bounded by the System absolute lifetime.
        if (originalAuthTime is not null
            && HasReachedAbsoluteLifetime(originalAuthTime.Value, await _sessionPolicyProvider.GetSystemPolicyAsync()))
        {
            return ReauthRequired<string>();
        }

        var authTime = originalAuthTime ?? DateTimeOffset.UtcNow;
        var token = await _tokenService.GenerateTenantlessTokenAsync(userId, CreateAuthTimeClaims(authTime));
        if (token is null)
        {
            return OperationResult<string>.NotFound("User not found");
        }

        return OperationResult<string>.Ok(token);
    }

    /// <inheritdoc />
    public async Task<OperationResult<SetTenantResponseDto>> SetTenantAsync(Guid userId, Guid? tenantId, DateTimeOffset? originalAuthTime = null)
    {
        // 0. Tenant selection must not extend a session past its absolute lifetime.
        //    A named tenant is held to that tenant's lifetime (which may be shorter than the
        //    System value); without one, the System lifetime applies.
        if (originalAuthTime is not null)
        {
            var policy = tenantId is not null
                ? await _sessionPolicyProvider.GetPolicyForTenantAsync(tenantId.Value)
                : await _sessionPolicyProvider.GetSystemPolicyAsync();

            if (HasReachedAbsoluteLifetime(originalAuthTime.Value, policy))
            {
                return ReauthRequired<SetTenantResponseDto>();
            }
        }

        // 1. Query all tenant memberships for user, then filter to active memberships only.
        //    An inactive (soft-disabled) membership must not be selectable for sign-in.
        var membershipsResult = await _userTenantRepository.GetAllMembershipsForUserAsync(userId);
        if ((!membershipsResult.Success || membershipsResult.Data is null) && tenantId is null)
        {
            return OperationResult<SetTenantResponseDto>.Forbidden("User does not belong to any tenant");
        }

        // Tenant-level memberships only (GU-105 G10): the System scope is not a tenant
        var memberships = TenantMemberships.Of(membershipsResult.Data ?? []).Where(m => m.IsActive).ToList();

        // 2. If no active memberships → return Forbidden, unless a tenant is chosen: a parent tenant's
        //    Admin or a System Admin may enter a tenant without a membership there (design §6)
        if (memberships.Count == 0 && tenantId is null)
        {
            return OperationResult<SetTenantResponseDto>.Forbidden("User does not belong to any tenant");
        }

        // Resolve auth_time: preserve originalAuthTime if provided (tenant re-selection),
        // otherwise set to now (first issuance from pending-selection Keycloak principal).
        var authTime = originalAuthTime ?? DateTimeOffset.UtcNow;
        var authTimeClaims = CreateAuthTimeClaims(authTime);

        // 3. If tenantId is null → auto-select or return list
        if (tenantId is null)
        {
            if (memberships.Count == 1)
            {
                // Auto-select the single tenant, which may have a shorter lifetime than the System value
                var membership = memberships[0];
                if (originalAuthTime is not null
                    && HasReachedAbsoluteLifetime(
                        originalAuthTime.Value,
                        await _sessionPolicyProvider.GetPolicyForTenantAsync(membership.TenantId)))
                {
                    return ReauthRequired<SetTenantResponseDto>();
                }

                var token = await _tokenService.GenerateTokenAsync(userId, membership.TenantId, authTimeClaims);

                if (token is null)
                {
                    return OperationResult<SetTenantResponseDto>.NotFound("User not found");
                }

                var response = new SetTenantResponseDto(false, null, token);
                return OperationResult<SetTenantResponseDto>.Ok(response);
            }

            // Multiple memberships — return tenant list (single batch query, bypassing tenant filter).
            // If the lookup fails outright, surface the error rather than silently returning
            // a selection-required response with an empty list (which would be a confusing UX).
            var membershipTenantIds = memberships.Select(m => m.TenantId).ToList();
            var tenantsResult = await _tenantRepository.GetByIdsBypassFilterAsync(membershipTenantIds);
            if (!tenantsResult.Success || tenantsResult.Data is null)
            {
                return OperationResult<SetTenantResponseDto>.Fail(
                    "Unable to load tenant details", 500);
            }

            var tenantsById = tenantsResult.Data.ToDictionary(t => t.Id);

            var tenantList = new List<TenantListItemDto>();
            foreach (var membership in memberships)
            {
                if (tenantsById.TryGetValue(membership.TenantId, out var tenant))
                {
                    tenantList.Add(new TenantListItemDto(tenant.Id, tenant.Name, null));
                }
            }

            var multiResponse = new SetTenantResponseDto(true, tenantList, null);
            return OperationResult<SetTenantResponseDto>.Ok(multiResponse);
        }

        // 4. If tenantId specified → validate active membership and issue token
        var belongsToTenant = memberships.Any(m => m.TenantId == tenantId.Value)
            || await CanEnterTenantAsync(userId, tenantId.Value);
        if (!belongsToTenant)
        {
            return OperationResult<SetTenantResponseDto>.Forbidden("User does not belong to the specified tenant");
        }

        var selectedToken = await _tokenService.GenerateTokenAsync(userId, tenantId.Value, authTimeClaims);
        if (selectedToken is null)
        {
            return OperationResult<SetTenantResponseDto>.NotFound("User not found");
        }

        var selectedResponse = new SetTenantResponseDto(false, null, selectedToken);
        return OperationResult<SetTenantResponseDto>.Ok(selectedResponse);
    }

    /// <inheritdoc />
    public async Task<OperationResult<string>> RefreshTokenAsync(
        Guid userId, Guid tenantId, DateTimeOffset originalAuthTime, string? scopeClaim = null)
    {
        // 0. A refresh must not extend a session past the tenant's absolute lifetime.
        if (HasReachedAbsoluteLifetime(originalAuthTime, await _sessionPolicyProvider.GetPolicyForTenantAsync(tenantId)))
        {
            return ReauthRequired<string>();
        }

        // 1. Re-validate user still has an active membership in the tenant.
        //    An inactive membership must not be refreshable.
        //    Or the user may still enter it without one (an Admin above, a System Admin; design §6).
        var membershipsResult = await _userTenantRepository.GetAllMembershipsForUserAsync(userId);
        var belongsToTenant = membershipsResult is { Success: true, Data: not null }
            && membershipsResult.Data.Any(m => m.TenantId == tenantId && m.IsActive);
        if (!belongsToTenant && !await CanEnterTenantAsync(userId, tenantId))
        {
            return OperationResult<string>.Forbidden("User no longer belongs to the specified tenant");
        }

        // 2. Generate new token with fresh roles, preserving the original auth_time. The scope below
        //    the tenant is kept while it still exists under this tenant; otherwise the session is back
        //    at the tenant.
        var claims = CreateAuthTimeClaims(originalAuthTime).ToList();
        var keptScope = await ResolveScopeUnderTenantAsync(scopeClaim, tenantId);
        if (keptScope is not null)
        {
            claims.Add(new Claim(ScopeClaim.Type, ScopeClaim.Format(keptScope.Scope.LevelKey, keptScope.Scope.Scope.ScopeId)));
        }

        var token = await _tokenService.GenerateTokenAsync(userId, tenantId, claims);
        if (token is null)
        {
            return OperationResult<string>.NotFound("User not found");
        }

        return OperationResult<string>.Ok(token);
    }

    /// <inheritdoc />
    public async Task<OperationResult<string>> SetScopeAsync(
        Guid userId, string levelKey, Guid scopeId, DateTimeOffset? originalAuthTime, CancellationToken cancellationToken = default)
    {
        var level = string.IsNullOrWhiteSpace(levelKey) ? null : await _levels.GetAsync(levelKey, cancellationToken);
        if (level is null)
        {
            return OperationResult<string>.NotFound("Scope level not found");
        }

        // System: a tenantless session, whose current scope is System (GU-105), for System Admins and members
        if (level.Key == ScopeLevelKeys.System)
        {
            var systemChain = scopeId == ScopeIds.System
                ? await _chains.GetChainAsync(new ScopeRef(level.Id, scopeId), cancellationToken)
                : null;
            if (systemChain is null)
            {
                return OperationResult<string>.NotFound("Scope not found");
            }

            return await CanEnterAsync(userId, systemChain, cancellationToken)
                ? await IssueTenantlessSessionAsync(userId, originalAuthTime)
                : OperationResult<string>.Forbidden("User may not enter the System scope");
        }

        // A tenant is the tenant switch itself (and clears scp)
        if (level.Key == ScopeLevelKeys.Tenant)
        {
            var tenantResult = await SetTenantAsync(userId, scopeId, originalAuthTime);
            return tenantResult.Success && tenantResult.Data?.Token is { } tenantToken
                ? OperationResult<string>.Ok(tenantToken)
                : OperationResult<string>.Fail(tenantResult.Message, tenantResult.StatusCode, tenantResult.ErrorCode);
        }

        // 1. The scope and its chain; a stale or unknown id is 404
        var chain = scopeId == Guid.Empty ? null : await _chains.GetChainAsync(new ScopeRef(level.Id, scopeId), cancellationToken);
        if (chain is null)
        {
            return OperationResult<string>.NotFound("Scope not found");
        }

        if (chain.OwningTenant is not { } owningTenant)
        {
            return OperationResult<string>.BadRequest("The scope is not inside a tenant.");
        }

        var tenantId = owningTenant.Scope.ScopeId;

        // 2. Who may enter (design §6): a System Admin, a member of the scope, a holder of a role counted
        //    there, or someone who may manage it from above
        if (!await CanEnterAsync(userId, chain, cancellationToken))
        {
            return OperationResult<string>.Forbidden("User may not enter this scope");
        }

        // 3. The owning tenant's absolute lifetime, as set-tenant
        if (originalAuthTime is not null
            && HasReachedAbsoluteLifetime(originalAuthTime.Value, await _sessionPolicyProvider.GetPolicyForTenantAsync(tenantId)))
        {
            return ReauthRequired<string>();
        }

        // 4. tid is the owning tenant, scp the scope
        var claims = CreateAuthTimeClaims(originalAuthTime ?? DateTimeOffset.UtcNow).ToList();
        claims.Add(new Claim(ScopeClaim.Type, ScopeClaim.Format(level.Key, scopeId)));

        var token = await _tokenService.GenerateTokenAsync(userId, tenantId, claims);
        return token is null
            ? OperationResult<string>.NotFound("User not found")
            : OperationResult<string>.Ok(token);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<ScopeItemDto>>> ListSwitchableScopesAsync(
        Guid userId, string levelKey, Guid parentScopeId, FilterParams filter, CancellationToken cancellationToken = default)
    {
        var level = string.IsNullOrWhiteSpace(levelKey) ? null : await _levels.GetAsync(levelKey, cancellationToken);
        if (level is null)
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.NotFound("Scope level not found");
        }

        if (level.Key is ScopeLevelKeys.System or ScopeLevelKeys.Tenant)
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.BadRequest(
                "Only levels below the tenant are listed here; use GET /auth/me/tenants for tenants.");
        }

        var parentLevel = level.ParentLevelId is { } parentLevelId ? await _levels.GetAsync(parentLevelId, cancellationToken) : null;
        if (parentLevel is null || !_hierarchies.TryGetValue(level.Key, out var hierarchy))
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.BadRequest("The level's scopes cannot be listed.");
        }

        var parentChain = parentScopeId == Guid.Empty
            ? null
            : await _chains.GetChainAsync(new ScopeRef(parentLevel.Id, parentScopeId), cancellationToken);
        if (parentChain is null)
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.NotFound("Parent scope not found");
        }

        if (parentChain.OwningTenant is not { } owningTenant)
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.BadRequest("The parent scope is not inside a tenant.");
        }

        if (!await CanEnterAsync(userId, parentChain, cancellationToken))
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.Forbidden("User may not enter the parent scope");
        }

        // Design §6: every child for someone who may manage below the parent (a System Admin, an Admin
        // at or above it, auth.scopes.manage-below); otherwise the children the user is a member of
        if (!await CanManageBelowAsync(userId, parentChain, cancellationToken))
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.Ok(
                await MemberChildrenAsync(userId, level, parentScopeId, filter, cancellationToken));
        }

        var page = await hierarchy.GetChildrenAsync(parentLevel.Key, parentScopeId, filter, cancellationToken);
        return OperationResult<PaginatedData<ScopeItemDto>>.Ok(new PaginatedData<ScopeItemDto>
        {
            Items = page.Items.Select(n => new ScopeItemDto(level.Key, n.ScopeId, n.Name)).ToList(),
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalRecords = page.TotalRecords
        });
    }

    /// <inheritdoc />
    public async Task<SessionScopeDto?> DescribeScopeAsync(
        Guid userId, Guid? tenantId, string? scopeClaim, CancellationToken cancellationToken = default)
    {
        // A tenantless session's current scope is System; it is shown only to whoever may be there (G4)
        if (tenantId is not { } tid || tid == Guid.Empty)
        {
            var systemLevel = await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken);
            var systemChain = systemLevel is null
                ? null
                : await _chains.GetChainAsync(new ScopeRef(systemLevel.Id, ScopeIds.System), cancellationToken);
            return systemChain is not null && await CanEnterAsync(userId, systemChain, cancellationToken)
                ? new SessionScopeDto(systemChain.Scope.LevelKey, ScopeIds.System, systemChain.Scope.Name, [])
                : null;
        }

        var chain = await ResolveScopeUnderTenantAsync(scopeClaim, tid, cancellationToken);
        if (chain is null)
        {
            var tenantLevel = await _levels.GetAsync(ScopeLevelKeys.Tenant, cancellationToken);
            chain = tenantLevel is null ? null : await _chains.GetChainAsync(new ScopeRef(tenantLevel.Id, tid), cancellationToken);
        }

        if (chain is null)
        {
            return null;
        }

        var current = chain.Scope;
        return new SessionScopeDto(
            current.LevelKey,
            current.Scope.ScopeId,
            current.Name,
            chain.Nodes.Skip(1).Select(n => new ScopeItemDto(n.LevelKey, n.Scope.ScopeId, n.Name)).ToList());
    }

    /// <summary>
    /// The chain of an <c>scp</c> claim's scope when the claim is well formed, names a level below the
    /// tenant, and the scope still exists with <paramref name="tenantId"/> as its owning tenant; else null.
    /// </summary>
    private async Task<ScopeChain?> ResolveScopeUnderTenantAsync(
        string? scopeClaim, Guid tenantId, CancellationToken cancellationToken = default)
    {
        if (!ScopeClaim.TryParse(scopeClaim, out var levelKey, out var scopeId)
            || levelKey is ScopeLevelKeys.System or ScopeLevelKeys.Tenant)
        {
            return null;
        }

        var level = await _levels.GetAsync(levelKey, cancellationToken);
        if (level is null)
        {
            return null;
        }

        var chain = await _chains.GetChainAsync(new ScopeRef(level.Id, scopeId), cancellationToken);
        return chain?.OwningTenant?.Scope.ScopeId == tenantId ? chain : null;
    }

    /// <summary>
    /// Whether the user may make the scope their current one (design §6): a System Admin, an Active
    /// member there, a holder of a role counted there (a parent tenant's role in a child tenant), or
    /// someone who may manage it from above (<see cref="CanManageBelowAsync"/> at its parent).
    /// </summary>
    private async Task<bool> CanEnterAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty)
        {
            return false;
        }

        if (await _permissions.IsSystemAdminAsync(userId, cancellationToken))
        {
            return true;
        }

        var membership = await _memberships.GetAsync(userId, chain.Scope.Scope, cancellationToken);
        if (membership is { Success: true, Data.IsActive: true })
        {
            return true;
        }

        var report = await _permissions.GetEffectivePermissionsAsync(userId, chain.Scope.Scope, cancellationToken);
        if (report.Permissions.Grants.Count > 0)
        {
            return true;
        }

        return chain.Nodes.Count > 1
            && await CanManageBelowAsync(userId, new ScopeChain(chain.Nodes.Skip(1).ToList()), cancellationToken);
    }

    /// <summary>The tenant's chain, then <see cref="CanEnterAsync"/>; false for an unknown tenant.</summary>
    private async Task<bool> CanEnterTenantAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken = default)
    {
        var tenantLevel = await _levels.GetAsync(ScopeLevelKeys.Tenant, cancellationToken);
        var chain = tenantLevel is null || tenantId == Guid.Empty
            ? null
            : await _chains.GetChainAsync(new ScopeRef(tenantLevel.Id, tenantId), cancellationToken);
        return chain is not null && await CanEnterAsync(userId, chain, cancellationToken);
    }

    /// <summary>
    /// Whether the user may manage the scopes below the chain's scope: <c>auth.scopes.manage-below</c>
    /// there or above (<see cref="ScopeRightFinder"/>). System Admins and Admins hold it.
    /// </summary>
    private async Task<bool> CanManageBelowAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken)
        => await new ScopeRightFinder(_permissions).FindAsync(
            userId, GroundUp.Auth.Core.PermissionKeysAuth.ScopesManageBelow, chain, cancellationToken) is not null;

    /// <summary>
    /// The children of <paramref name="parentScopeId"/> at <paramref name="level"/> where the user has an
    /// Active membership, by name, paged and searched in memory (a user has few).
    /// </summary>
    private async Task<PaginatedData<ScopeItemDto>> MemberChildrenAsync(
        Guid userId, ScopeLevelDto level, Guid parentScopeId, FilterParams filter, CancellationToken cancellationToken)
    {
        var memberships = await _memberships.GetForUserAsync(userId, level.Id, cancellationToken);
        var items = new List<ScopeItemDto>();
        foreach (var membership in (memberships.Data ?? []).Where(m => m.IsActive))
        {
            var chain = await _chains.GetChainAsync(new ScopeRef(level.Id, membership.ScopeId), cancellationToken);
            if (chain is { Nodes.Count: > 1 } && chain.Nodes[1].Scope.ScopeId == parentScopeId)
            {
                items.Add(new ScopeItemDto(level.Key, membership.ScopeId, chain.Scope.Name));
            }
        }

        var search = filter.SearchTerm?.Trim();
        var matching = items
            .Where(i => string.IsNullOrEmpty(search) || i.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var pageNumber = Math.Max(filter.PageNumber, 1);
        return new PaginatedData<ScopeItemDto>
        {
            Items = matching.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList(),
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalRecords = matching.Count
        };
    }

    private static bool HasReachedAbsoluteLifetime(DateTimeOffset authTime, SessionPolicy policy)
        => DateTimeOffset.UtcNow - authTime >= policy.AbsoluteLifetime;

    private static OperationResult<T> ReauthRequired<T>()
        => OperationResult<T>.Fail(
            "Session has reached its maximum lifetime. Please sign in again.",
            401,
            ErrorCodes.ReauthRequired);

    /// <summary>
    /// Creates the auth_time claim as an additional claim for token generation.
    /// </summary>
    private static IEnumerable<Claim> CreateAuthTimeClaims(DateTimeOffset authTime)
    {
        return
        [
            new Claim("auth_time", authTime.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        ];
    }
}
