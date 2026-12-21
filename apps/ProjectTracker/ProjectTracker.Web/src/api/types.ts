/** DTO types for the endpoints the app calls. Written by hand for now (generating them from the OpenAPI document is a later decision). */

/** GET /auth/me. Times are UTC ISO 8601 strings, or null when the token lacks the claim. */
export interface MeDto {
  /** The GroundUp user id, or the identity provider's subject for a token on the tenant picker. */
  userId: string;
  email: string | null;
  displayName: string | null;
  /** Null when the session has no current tenant. */
  tenantId: string | null;
  /**
   * Where the session is (GU-105): the current scope with the scopes above it. Null for a session
   * with nowhere to be (no tenant and not allowed at System). Missing from older servers.
   */
  scope?: SessionScopeDto | null;
  roles: string[];
  /** Whether the user holds System Admin (GU-105), read from the database: a System session's token has no role claims. */
  isSystemAdmin?: boolean;
  /** True for a System Admin and for an Admin counted at the current scope: they pass every permission check (GU-96). */
  allPermissions: boolean;
  /** The permission keys held in the current tenant, sorted (denied keys left out). Empty when `allPermissions` is true. */
  permissions: string[];
  /** The keys explicitly denied in the current tenant, sorted (GU-103). Missing from older servers. */
  deniedPermissions?: string[];
  issuedAt: string | null;
  expiresAt: string | null;
  authTime: string | null;
}

/** One scope as the session and scope endpoints show it (GU-105). */
export interface ScopeItemDto {
  levelKey: string;
  scopeId: string;
  name: string;
  /** The scope's key at its level, for addresses (GU-117): an organization's slug, a project's key; null for System. */
  key?: string | null;
  /** Labels shown beside the name (GU-69: enterprise, provisioning); null for none. */
  tags?: string[] | null;
}

/** GET /api/scopes/resolve (GU-117): the scope an address names, and the scopes above it, most specific first. */
export interface ResolvedScopeDto {
  scope: ScopeItemDto;
  chain: ScopeItemDto[];
}

/** The session's current scope in GET /auth/me: the scope, and the scopes above it, most specific first, ending at System. */
export interface SessionScopeDto extends ScopeItemDto {
  chain: ScopeItemDto[];
  /**
   * The role the user has here as a member of the parent scope (GU-116), null when the scope has no
   * implicit role or the user does not qualify. Missing from older servers.
   */
  implicitRole?: ImplicitRoleDto | null;
}

/** Who may become a member of a scope of a level (GU-105 task 13); the API sends the number. */
export const MembershipRule = { AnyAncestor: 0, Parent: 1, None: 2 } as const;
export type MembershipRule = (typeof MembershipRule)[keyof typeof MembershipRule];

/** GET /api/scopes/levels: one registered level. */
export interface ScopeLevelDto {
  id: string;
  key: string;
  name: string;
  description: string | null;
  parentLevelId: string | null;
  inheritsRoles: boolean;
  allowsNesting: boolean;
  displayOrder: number;
  membershipRule: MembershipRule;
}

/**
 * GET /api/scopes/tree and /api/scopes/tree/search: one scope of the picker's tree, with its parent.
 * `canEnter` is false for a scope shown only because it leads to one the caller may enter.
 */
export interface ScopeTreeNodeDto extends ScopeItemDto {
  parentLevelKey: string | null;
  parentScopeId: string | null;
  canEnter: boolean;
}

/** A membership at a scope (GU-105), as the add endpoints return it. `status` is a MembershipStatus. */
export interface MembershipDto {
  id: string;
  userId: string;
  levelId: string;
  scopeId: string;
  parentMembershipId: string | null;
  status: number;
}

/** GET /api/members/candidates: a person who could be added here, with the nearest scope above where they are a member. */
export interface AddableMemberDto {
  userId: string;
  email: string;
  displayName: string;
  memberOfLevelKey: string;
  memberOfScopeId: string;
  memberOfName: string;
}

/** POST /api/members/bulk: what happened to one person. `roleGiven` is null when no role was asked for or they were not added. */
export interface AddMemberOutcomeDto {
  userId: string;
  added: boolean;
  roleGiven: boolean | null;
  errorCode: string | null;
  message: string | null;
}

/** One entry of GET /auth/me/tenants. Standard tenants carry `current`; enterprise tenants carry `subdomain`. */
export interface MyTenantDto {
  id: string;
  name: string;
  slug: string;
  type: 'standard' | 'enterprise' | string;
  switchable: boolean;
  current?: boolean;
  subdomain?: string | null;
}

/** POST /auth/login and /auth/signup: the Keycloak address to send the whole page to. */
export interface SignInStartDto {
  redirectUrl: string;
}

/** POST /auth/organizations (201). */
export interface CreatedOrganizationDto {
  id: string;
  name: string;
  slug: string;
}

/** POST /auth/tenants/{id}/leave. `currentTenantId` is null when the session no longer has a current tenant. */
export interface LeaveTenantResultDto {
  success: boolean;
  currentTenantId: string | null;
}

/** POST /auth/logout. */
export interface LogoutResultDto {
  logoutUrl: string;
}

// ── Members, roles, invitations, join links (GU-90) ─────────────────────────
// Enums are numbers on the wire; see labels.ts.

/** One role a member holds, with every reason it was granted (RoleAssignmentSource values). */
export interface MemberRoleDto {
  roleId: string;
  roleName: string;
  sources: number[];
}

/** One entry of GET /api/members. `status` is a MembershipStatus (Active or Pending in the list). */
export interface TenantMemberDto {
  userId: string;
  email: string;
  displayName: string | null;
  status: number;
  roles: MemberRoleDto[];
}

/** One grant behind a permission's outcome (GU-103). A Tenant Admin source has no policy. */
export interface PermissionSourceDto {
  tenantId: string;
  tenantName: string;
  roleId: string;
  roleName: string;
  policyId: string | null;
  policyName: string | null;
  effect: PermissionEffect | null;
  /** False for a Deny that does not count because the member is Tenant Admin in its tenant. */
  applies: boolean;
  /**
   * For a role held through the scope's implicit role (GU-116), the parent scope whose members hold it;
   * null for a role the member was given. Missing from older servers.
   */
  implicitFromScopeId?: string | null;
  /** The parent scope's name, for an implicit role. */
  implicitFromName?: string | null;
}

/**
 * GET and PUT /api/scopes/{levelKey}/{scopeId}/implicit-role (GU-116): the role every member of the
 * parent scope holds here, without being a member. Null for none.
 */
export interface ImplicitRoleDto {
  roleId: string;
  roleName: string;
  ownerLevelKey: string;
  ownerScopeId: string;
  ownerName: string;
  parentLevelKey: string;
  parentScopeId: string;
  parentName: string;
}

/** DELETE /api/members/{userId} (GU-116): whether the person keeps the scope's implicit role as a member of its parent. */
export interface MemberRemovalDto {
  keepsImplicitRole: boolean;
}

/** One row of GET /api/members/{userId}/permissions. `effect` is an EffectiveDecision, `reason` an EffectiveReason (labels.ts). */
export interface EffectivePermissionDto {
  key: string;
  name: string;
  module: string;
  effect: number;
  reason: number;
  sources: PermissionSourceDto[];
}

/** POST /api/members/{userId}/roles/{roleId} (201). */
export interface UserRoleDto {
  id: string;
  userId: string;
  roleId: string;
  tenantId: string;
  roleName: string | null;
  source: number;
}

/** One entry of GET /api/roles (GU-95). */
export interface TenantRoleDto {
  id: string;
  name: string;
  description: string | null;
  roleType: number;
  tenantId: string;
  isSystem: boolean;
  isDefault: boolean;
  /** How many policies are attached (GU-97); 0 for Tenant Admin, which needs none. */
  policyCount: number;
  /** Distinct active members holding the role (GU-97d). */
  activeMemberCount: number;
  /** Distinct pending members holding it: open invitations to the role (GU-97d). */
  pendingMemberCount: number;
  /** The scope that owns the role (GU-105): its level, id and name. Missing from older servers. */
  ownerLevelKey?: string | null;
  ownerScopeId?: string | null;
  ownerName?: string | null;
  /** True when the role is defined above the current scope: it can be given out here, but changed only where it is defined. */
  isInherited?: boolean;
  /** The level where people receive the role (GU-105). */
  assignableLevelKey?: string | null;
}

/** A role–policy link (attach). */
export interface RolePolicyLink {
  id: string;
  roleId: string;
  policyId: string;
}

/**
 * POST /api/roles. The role is defined at the current scope; `assignableLevelKey` is the level where
 * people receive it: the current scope's level (the default) or a level below it (GU-105).
 */
export interface CreateRoleRequest {
  name: string;
  description?: string | null;
  assignableLevelKey?: string | null;
}

/** PUT /api/roles/{id}. Tenant Admin's name cannot change (its description can). */
export interface UpdateRoleRequest {
  name: string;
  description?: string | null;
}

/** A policy as the role's policy list returns it. */
export interface PolicyDto {
  id: string;
  name: string;
  description: string | null;
  tenantId: string;
}

/** A PermissionEffect (GU-103), as a number on the wire. */
export const PermissionEffect = { Allow: 0, Deny: 1 } as const;
export type PermissionEffect = (typeof PermissionEffect)[keyof typeof PermissionEffect];

/** A policy in the policies list: its allowed and denied keys and how many roles use it. */
export interface TenantPolicyDto {
  id: string;
  name: string;
  description: string | null;
  /** The keys the policy allows. */
  permissionKeys: string[];
  roleCount: number;
  /** The keys the policy denies (GU-103). */
  deniedPermissionKeys: string[];
  /** The scope that owns the policy (GU-105). Missing from older servers. */
  ownerLevelKey?: string | null;
  ownerScopeId?: string | null;
  ownerName?: string | null;
  /** True when the policy is defined above the current scope: read-only here. */
  isInherited?: boolean;
}

/** A permission of a policy with the policy's effect on it (GU-103). */
export interface PolicyPermissionEntryDto extends PermissionDto {
  effect: PermissionEffect;
}

/** GET /api/policies/{id}: the policy with its permissions and the roles using it. */
export interface PolicyDetailDto {
  id: string;
  name: string;
  description: string | null;
  permissions: PolicyPermissionEntryDto[];
  roles: EntityRefDto[];
  /** The scope that owns the policy (GU-105); a policy owned above the current scope is read-only here. */
  ownerScopeId?: string | null;
}

/** POST /api/policies. Keys must be in the catalogue; System-only keys are refused; a key cannot be in both lists. */
export interface CreatePolicyRequest {
  name: string;
  description?: string | null;
  permissionKeys?: string[];
  deniedPermissionKeys?: string[];
}

/** PUT /api/policies/{id}: name and description only (the permissions have their own call). */
export interface UpdatePolicyRequest {
  name: string;
  description?: string | null;
}

/** An id and a name, for links (the roles using a policy, the policies granting a permission). */
export interface EntityRefDto {
  id: string;
  name: string;
}

/** A PermissionAccessLevel (GU-118), as a number on the wire like PermissionEffect: the editor groups by it. */
export const PermissionAccessLevel = { Read: 0, Write: 1, PermissionsManagement: 2 } as const;
export type PermissionAccessLevel = (typeof PermissionAccessLevel)[keyof typeof PermissionAccessLevel];

/** A permission of the catalogue. `key` is what the API checks; `name` is for people. */
export interface PermissionDto {
  id: string;
  key: string;
  name: string;
  description: string | null;
  module: string;
  /** The resource the key names (`members` in `auth.members.read`); the module for a two-part key. */
  resource: string;
  accessLevel: PermissionAccessLevel;
  /** Keys this permission is not much use without: advice for the policy editor, the check ignores it. */
  requires: string[];
}

/** A permission of a role's policies: the policies allowing it and those denying it (a Deny wins, GU-103). */
export interface RolePermissionDto {
  key: string;
  name: string;
  module: string;
  grantedBy: EntityRefDto[];
  deniedBy?: EntityRefDto[];
}

/** GET /api/roles/{id}/permissions. `allPermissions` is true for Tenant Admin (no list then). */
export interface RolePermissionsDto {
  roleId: string;
  allPermissions: boolean;
  permissions: RolePermissionDto[];
}

/** An invitation (GU-68). The token is never returned; the link is only in the email. `status` is an InvitationStatus. */
export interface InvitationDto {
  id: string;
  tenantId: string;
  email: string;
  roleId: string;
  roleName: string | null;
  userId: string;
  createdByUserId: string;
  expiresAt: string;
  status: number;
  acceptedByUserId: string | null;
  acceptedAt: string | null;
  revokedAt: string | null;
  createdAt: string;
}

/** POST /api/invitations. `expiresAt` (UTC) can only shorten the configured lifetime. */
/** Several invitations with one role (GU-69 part 2): at most {@link MaxInvitationEmails} emails. */
export interface CreateInvitationsRequest {
  emails: string[];
  roleId: string;
  expiresAt?: string;
}

/** The most emails one bulk invitation request takes (CreateInvitationsDto.MaxEmails). */
export const MaxInvitationEmails = 50;

/** What became of one email of a bulk invitation request. */
export type InvitationBatchOutcome = 'created' | 'alreadyMember' | 'alreadyInvited' | 'invalid' | 'refused';

/** One email's result: the invitation and its link (shown once) when created, else why not. */
export interface InvitationBatchItemDto {
  email: string;
  outcome: InvitationBatchOutcome;
  invitation: InvitationDto | null;
  message: string | null;
  acceptUrl: string | null;
}

/**
 * An invitation just sent (created or resent) and its accept link (GU-69 part 3): returned once, since only the
 * token's hash is stored; the sender passes it on until invitation emails exist. Resend gives a new one.
 */
export interface SentInvitationDto {
  invitation: InvitationDto;
  acceptUrl: string;
}

/** A join link (GU-68). `status` is a JoinLinkStatus; `maxUses` null means unlimited. */
export interface JoinLinkDto {
  id: string;
  tenantId: string;
  roleId: string;
  roleName: string | null;
  createdByUserId: string;
  expiresAt: string | null;
  maxUses: number | null;
  useCount: number;
  status: number;
  revokedAt: string | null;
  createdAt: string;
}

/** POST /api/join-links and POST /api/join-links/{id}/regenerate: the token is shown only here. */
export interface CreatedJoinLinkDto {
  link: JoinLinkDto;
  token: string;
}

/** POST /api/join-links. */
export interface CreateJoinLinkRequest {
  roleId: string;
  expiresAt?: string;
  maxUses?: number;
}

/**
 * POST /auth/invitations/lookup and /auth/join-links/lookup. When not usable, `reason` is one of
 * not_found, revoked, expired, accepted (invitations) or used_up (join links).
 */
export interface TokenLookupDto {
  usable: boolean;
  reason: string | null;
  organizationName: string | null;
  roleName: string | null;
  /** An enterprise organization's own address (invitations only, GU-69 part 2): the link must be opened there. */
  organizationOrigin?: string | null;
}

/** One email kept by the sample's Development mailbox (GET /api/dev/invitation-emails). */
export interface DevEmailDto {
  invitationId: string;
  to: string;
  organizationName: string;
  roleName: string;
  acceptUrl: string;
  expiresAt: string;
  sentAt: string;
}

// ── Settings (GU-91) ─────────────────────────────────────────

/** The setting data types, as numbers (SettingDataType). */
export const SettingDataType = { String: 0, Int: 1, Long: 2, Decimal: 3, Bool: 4, DateTime: 5, Date: 6, Json: 7 } as const;
export type SettingDataType = (typeof SettingDataType)[keyof typeof SettingDataType];

export interface SettingOptionDto {
  id: string;
  value: string;
  label: string;
  displayOrder: number;
  isDefault: boolean;
  parentOptionValue: string | null;
}

export interface SettingDefinitionDto {
  id: string;
  key: string;
  dataType: SettingDataType;
  defaultValue: string | null;
  groupId: string | null;
  displayName: string;
  description: string | null;
  placeholder: string | null;
  category: string | null;
  displayOrder: number;
  isVisible: boolean;
  isReadOnly: boolean;
  allowMultiple: boolean;
  isEncrypted: boolean;
  isSecret: boolean;
  isRequired: boolean;
  minValue: string | null;
  maxValue: string | null;
  minLength: number | null;
  maxLength: number | null;
  regexPattern: string | null;
  validationMessage: string | null;
  dependsOnKey: string | null;
  dependsOnOperator: string | null;
  dependsOnValue: string | null;
  allowedLevelIds: string[];
  options: SettingOptionDto[];
}

/** An option in POST/PUT /api/settings/definitions. */
export interface SettingOptionRequest {
  value: string;
  label: string;
  displayOrder: number;
  isDefault: boolean;
  parentOptionValue: string | null;
}

/** The body of POST and PUT /api/settings/definitions (Create/UpdateSettingDefinitionDto). */
export type SettingDefinitionRequest = Omit<SettingDefinitionDto, 'id' | 'options'> & { options: SettingOptionRequest[] };

/** The body of POST and PUT /api/settings/groups (Create/UpdateSettingGroupDto). */
export type SettingGroupRequest = Omit<SettingGroupDto, 'id'>;

/** A row of GET /api/settings: the value that applies at the tab's scope, and where it comes from. */
export interface ResolvedSettingDto {
  definition: SettingDefinitionDto;
  /** Masked (***REDACTED***) for a secret; null when nothing is set and there is no default. */
  effectiveValue: string | null;
  sourceLevelId: string | null;
  sourceScopeId: string | null;
  isInherited: boolean;
  /** Null: the definition's default. */
  sourceLevelKey: string | null;
  sourceName: string | null;
}

export interface SettingGroupDto {
  id: string;
  key: string;
  displayName: string;
  description: string | null;
  icon: string | null;
  displayOrder: number;
}

/** One scope of a setting's tree (GET /api/settings/{key}/values and .../children). */
export interface SettingNodeDto {
  levelId: string;
  levelKey: string;
  scopeId: string;
  name: string;
  hasValue: boolean;
  /** Null when none, secret, or not readable here. */
  value: string | null;
  valueId: string | null;
  effectiveValue: string | null;
  sourceLevelKey: string | null;
  sourceScopeId: string | null;
  canRead: boolean;
  /** May set the value here (settings.update). */
  canEdit: boolean;
  /** May clear the value here (settings.delete): a separate right from `canEdit` (GU-118). */
  canDelete: boolean;
  levelAllowed: boolean;
  canHaveChildren: boolean;
  /** The scope's key at its level, for links to it (GU-117); null for System. */
  key?: string | null;
}

export interface SettingChainDto {
  definition: SettingDefinitionDto;
  /** System first, the tab's scope last. */
  chain: SettingNodeDto[];
}

/** A stored setting value (PUT /api/settings/{key}). */
export interface SettingValueDto {
  id: string;
  settingDefinitionId: string;
  levelId: string;
  scopeId: string;
  value: string | null;
}
