using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Attributes;
using GroundUp.Core.Models;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services.Membership;

/// <summary>
/// Administration of the members of the current scope (GU-68 Requirement 5, GU-105 design §5.4): the
/// session's scope, else its tenant, else System. Registered by <c>AddGroundUpAuth</c> through the
/// authorization proxy, so the permissions below are enforced for HTTP and SDK callers alike. Adding
/// and removing members are checked by the service instead, because the right may be held at a scope
/// above (with <c>auth.scopes.manage-below</c>). Role changes for members go through
/// <see cref="Roles.IUserRoleService"/>.
/// </summary>
public interface IMemberManagementService
{
    /// <summary>
    /// Lists the current scope's Active and Pending members with their roles there and each role's
    /// sources, by email unless sorted. Sort: <c>email</c>, <c>displayName</c>, <c>status</c>; filter:
    /// <c>status</c>; search: email and display name. Other fields are ignored.
    /// </summary>
    /// <returns>A page of members; 404 when there is no current scope.</returns>
    [RequiresPermission(PermissionKeysAuth.MembersRead)]
    Task<OperationResult<PaginatedData<TenantMemberDto>>> ListMembersAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The current scope's Active and Pending members holding the role there (GU-97d, GU-105 G9), with
    /// the same fields as <see cref="ListMembersAsync"/>. 404 when the role is not visible at the scope
    /// (owned at it or above).
    /// </summary>
    [RequiresPermission(PermissionKeysAuth.MembersRead, PermissionKeysAuth.RolesRead)]
    Task<OperationResult<PaginatedData<TenantMemberDto>>> ListRoleMembersAsync(
        Guid roleId,
        FilterParams filterParams,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a member to the current scope (GU-105 design §5.4). The caller holds
    /// <c>auth.members.manage</c> at the scope, or above it together with
    /// <c>auth.scopes.manage-below</c>. The person must meet the level's membership rule (task 13: an
    /// Active member of the scope above, or of any scope above; nobody under rule None). Not
    /// allowed at System (see <see cref="AddSystemMemberAsync"/>) nor directly under System: people
    /// join an organization through organization creation, invitations and join links. An Inactive
    /// membership is reactivated; the memberships below it stay Inactive (G7).
    /// </summary>
    /// <returns>
    /// The membership (201 when new, 200 when it was there or reactivated); 400 at System or directly
    /// under it; 403 without the right; 404 when there is no current scope; 409 <c>NOT_A_MEMBER</c>
    /// when the person does not meet the rule; 400 <c>INVITATION_REQUIRED</c> under rule None.
    /// </returns>
    Task<OperationResult<MembershipDto>> AddMemberAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds several people at the current scope (GU-105 task 13), each as <see cref="AddMemberAsync"/>
    /// would, and gives each the role when one is named. Each person is handled on their own: those who
    /// can be added are, and the others are reported with the reason. The scope and the role are
    /// checked once first; when either fails nobody is added.
    /// </summary>
    /// <returns>
    /// One outcome per person (200); 400 for no people, more than 100, or a scope where nobody can be
    /// added; 403 without the right to add here or to give the role; 404 for no current scope or an
    /// unknown role.
    /// </returns>
    Task<OperationResult<IReadOnlyList<AddMemberOutcomeDto>>> AddMembersAsync(AddMembersDto request, CancellationToken cancellationToken = default);

    /// <summary>
    /// The people who could be added at the current scope (GU-105 task 13): Active members of the scope
    /// directly above (rule <see cref="GroundUp.Core.Scopes.MembershipRule.Parent"/>) or of any scope
    /// above (<see cref="GroundUp.Core.Scopes.MembershipRule.AnyAncestor"/>), who are not members here
    /// yet, each with the nearest of those scopes. Same checks as <see cref="AddMemberAsync"/>.
    /// Sort: <c>email</c>, <c>displayName</c>; search: email and display name.
    /// </summary>
    /// <returns>The page; 400, 403 and 404 as for <see cref="AddMemberAsync"/>.</returns>
    Task<OperationResult<PaginatedData<AddableMemberDto>>> ListAddableMembersAsync(
        FilterParams filterParams, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds a System member by email (GU-105 design §5.4), whatever the current scope. The person must
    /// have signed in at least once. Giving them a System role is a separate step.
    /// </summary>
    /// <returns>The membership (201 when new, 200 when it was there or reactivated); 404 for an unknown email.</returns>
    [RequiresSystemAdmin]
    Task<OperationResult<MembershipDto>> AddSystemMemberAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a member from the current scope, like leaving: the membership and every membership of
    /// theirs below it become Inactive and their roles there are removed, in one transaction, and their
    /// existing tokens for the tenant stop working. The caller holds <c>auth.members.manage</c> at the
    /// scope, or above it together with <c>auth.scopes.manage-below</c>, and must be allowed to remove
    /// each role the member holds at the scope (so only an Admin can remove an Admin). The last active
    /// System Admin, and the last active Tenant Admin of a top-level tenant, cannot be removed.
    /// </summary>
    /// <returns>
    /// Success, saying whether the person keeps the scope's implicit role as a member of its parent
    /// (GU-116); 403 without the right or when a role the member holds may not be removed by the
    /// caller; 404 when the user is not an Active or Pending member; 409 <c>LAST_ADMIN</c> or
    /// <c>LAST_SUPERADMIN</c>.
    /// </returns>
    Task<OperationResult<MemberRemovalDto>> RemoveMemberAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// One Active or Pending member of the current scope, as a row of the members list (GU-103).
    /// </summary>
    /// <returns>The member; 404 when the user is not an Active or Pending member.</returns>
    [RequiresPermission(PermissionKeysAuth.MembersRead)]
    Task<OperationResult<TenantMemberDto>> GetMemberAsync(Guid userId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Explains a member's permissions (GU-103): one row per catalogue permission (System-only keys
    /// left out) with the outcome, the reason and the grants behind it. At the current scope, or at
    /// <paramref name="tenantId"/> and its parents when given (the hierarchy check); that tenant's chain
    /// must reach the current scope. Sort: <c>key</c>, <c>name</c>, <c>module</c>, <c>effect</c>;
    /// filter: <c>module</c>, <c>effect</c>; search: key and name. By module then key unless sorted.
    /// </summary>
    /// <returns>
    /// A page of rows; 404 when the user is not an Active or Pending member of the current scope, or
    /// when <paramref name="tenantId"/> is not at or below it.
    /// </returns>
    [RequiresPermission(PermissionKeysAuth.MembersRead, PermissionKeysAuth.PermissionsRead)]
    Task<OperationResult<PaginatedData<EffectivePermissionDto>>> GetEffectivePermissionsAsync(
        Guid userId,
        FilterParams filterParams,
        Guid? tenantId = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// As <see cref="GetEffectivePermissionsAsync(Guid, FilterParams, Guid?, CancellationToken)"/>, at
    /// <paramref name="at"/>: the current scope when null, else any scope at or below it (GU-105, for
    /// example a team of the current tenant).
    /// </summary>
    /// <returns>A page of rows; 404 when the user is not a member of the current scope, or the scope is not at or below it.</returns>
    [RequiresPermission(PermissionKeysAuth.MembersRead, PermissionKeysAuth.PermissionsRead)]
    Task<OperationResult<PaginatedData<EffectivePermissionDto>>> GetEffectivePermissionsAsync(
        Guid userId,
        FilterParams filterParams,
        ScopeTargetDto? at,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// The System members (GU-105 design §8.1), whatever the current scope, with their System roles.
    /// Same sort, filter and search as <see cref="ListMembersAsync"/>.
    /// </summary>
    [RequiresSystemAdmin]
    Task<OperationResult<PaginatedData<TenantMemberDto>>> ListSystemMembersAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a System member, whatever the current scope: their System roles go, and the memberships
    /// below it (none today). The last active System Admin cannot be removed.
    /// </summary>
    /// <returns>Success; 404 when the user is not a System member; 409 <c>LAST_SUPERADMIN</c>.</returns>
    [RequiresSystemAdmin]
    Task<OperationResult> RemoveSystemMemberAsync(Guid userId, CancellationToken cancellationToken = default);
}
