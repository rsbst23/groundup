namespace GroundUp.Auth.Core;

/// <summary>
/// Error codes returned by the authentication module's membership, role-assignment, invitation and
/// join-link operations (GU-68). General codes (NOT_FOUND, FORBIDDEN, CONFLICT and so on) are in
/// <see cref="GroundUp.Core.ErrorCodes"/>.
/// </summary>
public static class AuthErrorCodes
{
    /// <summary>The tenant's last active Tenant Admin cannot lose that role or leave.</summary>
    public const string LastAdmin = "LAST_ADMIN";

    /// <summary>The last active System Admin cannot lose that role.</summary>
    public const string LastSuperAdmin = "LAST_SUPERADMIN";

    /// <summary>The invited email already belongs to an active member of the tenant.</summary>
    public const string AlreadyMember = "ALREADY_MEMBER";

    /// <summary>The email already has a pending invitation to the tenant.</summary>
    public const string InvitationPending = "INVITATION_PENDING";

    /// <summary>The signed-in email does not match the invited email.</summary>
    public const string InvitationEmailMismatch = "INVITATION_EMAIL_MISMATCH";

    /// <summary>The identity provider has not verified the signed-in email, and verification is required.</summary>
    public const string EmailNotVerified = "EMAIL_NOT_VERIFIED";

    /// <summary>The invitation was revoked, expired, or its creator may no longer grant its role.</summary>
    public const string InvitationNoLongerValid = "INVITATION_NO_LONGER_VALID";

    /// <summary>The invitation was already accepted.</summary>
    public const string InvitationAlreadyUsed = "INVITATION_ALREADY_USED";

    /// <summary>The invitation belongs to a different organization than the host names.</summary>
    public const string InvitationWrongOrganization = "INVITATION_WRONG_ORGANIZATION";

    /// <summary>The <c>auth.invitations.accept-url</c> setting is empty.</summary>
    public const string InvitationUrlNotConfigured = "INVITATION_URL_NOT_CONFIGURED";

    /// <summary>The join link was revoked, expired, used up, or its creator may no longer grant its role.</summary>
    public const string JoinLinkNoLongerValid = "JOIN_LINK_NO_LONGER_VALID";

    /// <summary>The return URL given when starting a sign-in is not a path on this site (GU-87).</summary>
    public const string InvalidReturnUrl = "INVALID_RETURN_URL";

    /// <summary>The identity provider reported an error to the sign-in callback (for example access_denied).</summary>
    public const string IdpError = "IDP_ERROR";

    /// <summary>Invitations and join links are not available for enterprise tenants yet (GU-69).</summary>
    public const string EnterpriseNotSupported = "ENTERPRISE_NOT_SUPPORTED";

    /// <summary>
    /// Creating enterprise organizations is not set up: no provisioning credential, or no valid
    /// <c>auth.application.public-url</c> (GU-69).
    /// </summary>
    public const string EnterpriseNotConfigured = "ENTERPRISE_NOT_CONFIGURED";

    /// <summary>The deployment's, or the caller's, limit of enterprise organizations is reached (GU-69).</summary>
    public const string EnterpriseLimitReached = "ENTERPRISE_LIMIT_REACHED";

    /// <summary>Another role of the tenant has the same name, ignoring case (GU-95).</summary>
    public const string RoleNameTaken = "ROLE_NAME_TAKEN";

    /// <summary>
    /// The role cannot be deleted because members hold it, invitations or join links grant it, or it
    /// is the tenant's default role. The response's <c>errors</c> list the reasons (GU-95).
    /// </summary>
    public const string RoleInUse = "ROLE_IN_USE";

    /// <summary>
    /// The role is built in (Tenant Admin): it cannot be renamed, deleted or made the default role (GU-95).
    /// </summary>
    public const string RoleIsBuiltIn = "ROLE_IS_BUILT_IN";

    /// <summary>Another policy of the tenant has the same name, ignoring case (GU-96).</summary>
    public const string PolicyNameTaken = "POLICY_NAME_TAKEN";

    /// <summary>
    /// The policy cannot be deleted because roles use it. The response's <c>errors</c> name them (GU-96).
    /// </summary>
    public const string PolicyInUse = "POLICY_IN_USE";

    /// <summary>
    /// The caller tried to grant permissions they do not hold themselves (a policy's permissions, a
    /// policy attached to a role, or a role granted to someone). The response's <c>errors</c> list the
    /// missing keys (GU-96).
    /// </summary>
    public const string PermissionNotHeld = "PERMISSION_NOT_HELD";

    /// <summary>
    /// The role cannot be granted to the person at this scope because they have no Active membership
    /// there (409, GU-105). Granting a role never creates or reactivates a membership.
    /// </summary>
    public const string NotAMember = "NOT_A_MEMBER";

    /// <summary>
    /// People cannot be added directly at this scope: its level's membership rule is None, so they join
    /// by invitation (400, GU-105 task 13; invitations to any scope are GU-109). Also a sign-in on an enterprise
    /// organization's host by someone who is not a member and may not join without an invitation (403, GU-69 part 2).
    /// </summary>
    public const string InvitationRequired = "INVITATION_REQUIRED";

    /// <summary>
    /// The role cannot be assigned at this scope: its level is another level (for example a Team
    /// role at a tenant) (400, GU-105).
    /// </summary>
    public const string RoleNotAssignableHere = "ROLE_NOT_ASSIGNABLE_HERE";

    /// <summary>
    /// The scope cannot have an implicit role: it is System, or its parent is System (a top-level
    /// organization), so it has no parent whose members could hold the role (400, GU-116).
    /// </summary>
    public const string ScopeHasNoParent = "SCOPE_HAS_NO_PARENT";

    /// <summary>
    /// An address names no organization: <c>tenant</c> was left out on a host that does not name one
    /// (400, GU-117).
    /// </summary>
    public const string TenantRequired = "TENANT_REQUIRED";

    /// <summary>An address names a level that is not directly under the organization (400, GU-117).</summary>
    public const string LevelNotUnderTenant = "LEVEL_NOT_UNDER_TENANT";

    /// <summary>A System Admin sign-in (<c>/auth/login?system=true</c>) by someone who is not one (403, GU-117).</summary>
    public const string SystemAdminRequired = "SYSTEM_ADMIN_REQUIRED";

    /// <summary>
    /// The request's <c>X-GroundUp-Scope</c> header is not <c>{levelKey}:{scopeId}</c> (400, GU-112).
    /// </summary>
    public const string InvalidScope = "INVALID_SCOPE";

    /// <summary>
    /// The scope the request names does not exist, or the caller may not enter it (404, GU-112). Both
    /// get this answer, so a refusal does not confirm that a scope exists.
    /// </summary>
    public const string ScopeNotFound = "SCOPE_NOT_FOUND";

    /// <summary>
    /// The API has no usable key to prove its identity to the identity provider: not set up yet, the key could not be
    /// decrypted, or its provider failed (503, GU-143).
    /// </summary>
    public const string ClientKeyUnavailable = "CLIENT_KEY_UNAVAILABLE";

    /// <summary>An imported client key is not accepted: its format, algorithm or size, or it is already in use (400, GU-143).</summary>
    public const string ClientKeyInvalid = "CLIENT_KEY_INVALID";
    /// <summary>
    /// A sign-in callback that came back to an enterprise organization's host from another realm than its own (400,
    /// GU-69 part 2).
    /// </summary>
    public const string WrongRealm = "WRONG_REALM";
    /// <summary>
    /// A sign-in on an enterprise organization's host by someone an admin removed from it (403, GU-69 part 2): they are not
    /// added again, whatever the join policy.
    /// </summary>
    public const string AccessRemoved = "ACCESS_REMOVED";
    /// <summary>A setting only enterprise organizations have, asked of a standard one (422, GU-69 part 2).</summary>
    public const string EnterpriseOnly = "ENTERPRISE_ONLY";
}
