using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Results;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Services.Membership;

/// <summary>
/// Default <see cref="IMembershipService"/>. Leaving ends the tenant membership and the memberships
/// below it (<see cref="MembershipCascade"/>), which records a token revocation cutoff for the user and
/// tenant (<see cref="ITokenRevocationStore"/>) and evicts the user's cached permissions.
/// </summary>
public sealed class MembershipService : IMembershipService
{
    private readonly ICurrentUser _currentUser;
    private readonly ITenantContext _tenantContext;
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly LastAdminGuard _lastAdminGuard;
    private readonly IAuthSessionService _authSessionService;
    private readonly ITenantRepository _tenantRepository;
    private readonly ILogger<MembershipService> _logger;
    private readonly IMembershipRepository _membershipRepository;
    private readonly IScopeLevelRegistry _levels;
    private readonly MembershipCascade _cascade;

    /// <summary>
    /// Initializes a new instance of <see cref="MembershipService"/>.
    /// </summary>
    /// <param name="currentUser">The signed-in user.</param>
    /// <param name="tenantContext">The session's current tenant.</param>
    /// <param name="userTenantRepository">Membership persistence.</param>
    /// <param name="lastAdminGuard">Keeps at least one active Tenant Admin per tenant.</param>
    /// <param name="authSessionService">Issues the tenantless session token.</param>
    /// <param name="tenantRepository">Loads tenant details for the tenant list.</param>
    /// <param name="logger">Logger.</param>
    /// <param name="membershipRepository">Memberships at any scope.</param>
    /// <param name="levels">The registered levels.</param>
    /// <param name="cascade">Ends a membership and the memberships below it (GU-105).</param>
    public MembershipService(
        ICurrentUser currentUser,
        ITenantContext tenantContext,
        IUserTenantRepository userTenantRepository,
        LastAdminGuard lastAdminGuard,
        IAuthSessionService authSessionService,
        ITenantRepository tenantRepository,
        ILogger<MembershipService> logger,
        IMembershipRepository membershipRepository,
        IScopeLevelRegistry levels,
        MembershipCascade cascade)
    {
        _membershipRepository = membershipRepository;
        _levels = levels;
        _cascade = cascade;
        _tenantRepository = tenantRepository;
        _currentUser = currentUser;
        _tenantContext = tenantContext;
        _userTenantRepository = userTenantRepository;
        _lastAdminGuard = lastAdminGuard;
        _authSessionService = authSessionService;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult<LeaveTenantResult>> LeaveTenantAsync(
        Guid tenantId,
        DateTimeOffset? originalAuthTime,
        CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult<LeaveTenantResult>.Unauthorized();
        }

        // 1. The user must have an active membership in the tenant
        if (!await IsActiveMemberAsync(userId, tenantId, cancellationToken))
        {
            return OperationResult<LeaveTenantResult>.NotFound("User is not a member of this tenant.");
        }

        // 2. Only the last active Tenant Admin is blocked from leaving
        var guardResult = await _lastAdminGuard.CanLeaveTenantAsync(userId, tenantId, cancellationToken);
        if (!guardResult.Success)
        {
            return OperationResult<LeaveTenantResult>.Fail(guardResult.Message, 403, guardResult.ErrorCode);
        }

        // 3. End the tenant membership and every membership below it (GU-105), then their access:
        //    role-removed events, revoke tokens issued so far, drop cached permissions. Targets the
        //    tenant explicitly: the session may be scoped to a different tenant.
        var scope = await AuthScopeRefs.ForTenantAsync(_levels, tenantId, cancellationToken);
        var membership = scope is { } s ? await _membershipRepository.GetAsync(userId, s, cancellationToken) : null;
        if (membership is not { Success: true, Data: not null })
        {
            return OperationResult<LeaveTenantResult>.NotFound("User is not a member of this tenant.");
        }

        var ended = await _cascade.EndAsync(membership.Data, cancellationToken);
        if (!ended.Success)
        {
            return OperationResult<LeaveTenantResult>.Fail(ended.Message, ended.StatusCode, ended.ErrorCode);
        }

        // 5. Session outcome
        Guid? currentTenantId = _tenantContext.TenantId == Guid.Empty ? null : _tenantContext.TenantId;
        if (currentTenantId != tenantId)
        {
            // Left a different tenant (or the session was already tenantless): the session is unchanged
            return OperationResult<LeaveTenantResult>.Ok(new LeaveTenantResult(currentTenantId, SessionEnded: false, SessionToken: null));
        }

        // The user left the tenant they were working in. They are not moved into another tenant: the
        // session becomes tenantless and the client asks them to choose (or create) one.
        var tenantlessResult = await _authSessionService.IssueTenantlessSessionAsync(userId, originalAuthTime);
        var sessionToken = tenantlessResult.Success && !string.IsNullOrEmpty(tenantlessResult.Data)
            ? tenantlessResult.Data
            : null;

        return OperationResult<LeaveTenantResult>.Ok(new LeaveTenantResult(null, SessionEnded: true, sessionToken));
    }

    /// <inheritdoc />
    public async Task<bool> IsActiveMemberAsync(Guid userId, Guid tenantId, CancellationToken cancellationToken = default)
    {
        var membershipsResult = await _userTenantRepository.GetAllMembershipsForUserAsync(userId, cancellationToken);
        return membershipsResult.Success
            && membershipsResult.Data is not null
            && membershipsResult.Data.Any(m => m.TenantId == tenantId && m.IsActive);
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<MyTenantDto>>> GetMyTenantsAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult<IReadOnlyList<MyTenantDto>>.Unauthorized();
        }

        IReadOnlyList<MyTenantDto> none = [];

        var membershipsResult = await _userTenantRepository.GetAllMembershipsForUserAsync(userId, cancellationToken);
        if (!membershipsResult.Success || membershipsResult.Data is null)
        {
            return OperationResult<IReadOnlyList<MyTenantDto>>.Ok(none);
        }

        // Tenant-level memberships only (GU-105 G10)
        var tenantIds = TenantMemberships.Of(membershipsResult.Data).Where(m => m.IsActive).Select(m => m.TenantId).ToList();
        if (tenantIds.Count == 0)
        {
            return OperationResult<IReadOnlyList<MyTenantDto>>.Ok(none);
        }

        // System-level read: the user's tenants span tenant boundaries
        var tenantsResult = await _tenantRepository.GetByIdsBypassFilterAsync(tenantIds, cancellationToken);
        if (!tenantsResult.Success || tenantsResult.Data is null)
        {
            return OperationResult<IReadOnlyList<MyTenantDto>>.Ok(none);
        }

        var currentTenantId = _tenantContext.TenantId;
        IReadOnlyList<MyTenantDto> tenants = tenantsResult.Data
            .Select(t => string.IsNullOrEmpty(t.RealmName)
                ? new MyTenantDto(t.Id, t.Name, t.Slug, "standard", Switchable: true, Current: t.Id == currentTenantId, Subdomain: null)
                : new MyTenantDto(t.Id, t.Name, t.Slug, "enterprise", Switchable: false, Current: null, Subdomain: t.Slug))
            .ToList();

        return OperationResult<IReadOnlyList<MyTenantDto>>.Ok(tenants);
    }
}
