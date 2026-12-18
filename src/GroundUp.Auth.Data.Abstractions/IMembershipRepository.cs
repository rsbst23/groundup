using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Data.Abstractions;

/// <summary>
/// Memberships at any scope (GU-105 design §4.3). SYSTEM BYPASS: every method names its scope or
/// membership; none reads the current tenant. The membership rules (the level's membership rule, no direct
/// add under System, the cascade) are the membership service's; this repository stores and reads.
/// </summary>
public interface IMembershipRepository
{
    /// <summary>The user's membership at a scope, or NotFound.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<MembershipDto>> GetAsync(Guid userId, ScopeRef scope, CancellationToken cancellationToken = default);

    /// <summary>The user's memberships, optionally at one level only, in any status.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="levelId">A level to keep, or null for every level.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<List<MembershipDto>>> GetForUserAsync(Guid userId, Guid? levelId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// The members of a scope (Active and Pending), paged, each with the roles assigned at that scope.
    /// Sort: <c>email</c>, <c>displayName</c>, <c>status</c>; filter: <c>status</c>; search: email and
    /// display name.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="filterParams">Paging, sorting, filters and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<PaginatedData<TenantMemberDto>>> ListAtAsync(
        ScopeRef scope, FilterParams filterParams, CancellationToken cancellationToken = default);

    /// <summary>
    /// The Active members of a scope as people anyone there may see (GU-92): id and name only, sorted by
    /// name, searched by name only (never by email, which would reveal it), paged. Pending members are left out.
    /// </summary>
    /// <param name="scope">The scope.</param>
    /// <param name="filterParams">Paging and the search term; other fields are ignored.</param>
    /// <param name="onlyUserId">When given, only that user (to check one person).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<PaginatedData<ScopePersonDto>>> ListPeopleAtAsync(
        ScopeRef scope, FilterParams filterParams, Guid? onlyUserId = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// The people who could be added at <paramref name="target"/> (GU-105 task 13): active users with an
    /// Active membership at one of <paramref name="from"/> and no Active or Pending one at the target
    /// (an Inactive one is reactivated by adding). Paged; sort: <c>email</c>, <c>displayName</c>; search:
    /// email and display name. Each comes with the scopes of <paramref name="from"/> where they are a member.
    /// </summary>
    /// <param name="from">The scopes whose members qualify.</param>
    /// <param name="target">The scope they would be added to.</param>
    /// <param name="filterParams">Paging, sorting and search.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<PaginatedData<MemberCandidateDto>>> ListCandidatesAsync(
        IReadOnlyCollection<ScopeRef> from, ScopeRef target, FilterParams filterParams, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a membership. 400 when the parent membership is not the same user's; 409
    /// <c>CONFLICT</c> when the user already has a membership at the scope.
    /// </summary>
    /// <param name="membership">The membership; its id is ignored.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The stored membership, 201.</returns>
    Task<OperationResult<MembershipDto>> AddAsync(MembershipDto membership, CancellationToken cancellationToken = default);

    /// <summary>Sets a membership's status; NotFound for an unknown membership.</summary>
    /// <param name="membershipId">The membership.</param>
    /// <param name="status">The new status.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult> SetStatusAsync(Guid membershipId, MembershipStatus status, CancellationToken cancellationToken = default);

    /// <summary>
    /// Hangs a membership under another membership of the same user, or under none (the membership
    /// rule of its level decides which; the caller checks it). NotFound for an unknown membership.
    /// </summary>
    /// <param name="membershipId">The membership.</param>
    /// <param name="parentMembershipId">The new parent membership, or null.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult> SetParentAsync(Guid membershipId, Guid? parentMembershipId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The membership and every membership below it, top down (the cascade of a remove or leave).
    /// Empty when the membership is not the user's.
    /// </summary>
    /// <param name="userId">The user.</param>
    /// <param name="membershipId">The top membership.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    Task<OperationResult<List<MembershipDto>>> GetSubtreeAsync(Guid userId, Guid membershipId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks membership rows until the current transaction ends (GU-105 G11), in the order given.
    /// Call inside a unit-of-work transaction.
    /// </summary>
    /// <param name="membershipIds">The memberships, top down.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The ids that exist.</returns>
    Task<List<Guid>> LockAsync(IReadOnlyList<Guid> membershipIds, CancellationToken cancellationToken = default);
}
