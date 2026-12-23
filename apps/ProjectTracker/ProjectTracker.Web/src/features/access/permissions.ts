import type { MeDto } from '../../api/types';
import { useSession } from '../session/sessionQuery';

/**
 * The permission keys, as in the API's PermissionKeysAuth (GU-118): one key per operation, never implied
 * (`update` does not allow `read`). Every action checks its own key. A test compares this list with the
 * API's definitions, so it cannot drift.
 */
export const PermissionKeys = {
  RolesRead: 'auth.roles.read',
  RolesCreate: 'auth.roles.create',
  RolesUpdate: 'auth.roles.update',
  RolesDelete: 'auth.roles.delete',
  RolesAssign: 'auth.roles.assign',
  RolePoliciesCreate: 'auth.role-policies.create',
  RolePoliciesDelete: 'auth.role-policies.delete',
  MembersRead: 'auth.members.read',
  MembersCreate: 'auth.members.create',
  MembersDelete: 'auth.members.delete',
  InvitationsRead: 'auth.invitations.read',
  InvitationsCreate: 'auth.invitations.create',
  InvitationsUpdate: 'auth.invitations.update',
  InvitationsRevoke: 'auth.invitations.revoke',
  JoinLinksRead: 'auth.joinlinks.read',
  JoinLinksCreate: 'auth.joinlinks.create',
  JoinLinksUpdate: 'auth.joinlinks.update',
  JoinLinksRevoke: 'auth.joinlinks.revoke',
  ScopesDelegate: 'auth.scopes.delegate',
  PoliciesRead: 'auth.policies.read',
  PoliciesCreate: 'auth.policies.create',
  PoliciesUpdate: 'auth.policies.update',
  PoliciesDelete: 'auth.policies.delete',
  PermissionsRead: 'auth.permissions.read',
  SignInRead: 'auth.sign-in.read',
  SignInUpdate: 'auth.sign-in.update',
  SettingsRead: 'settings.read',
  SettingsUpdate: 'settings.update',
  SettingsDelete: 'settings.delete',
  SettingsBelowRead: 'settings.below.read',
  SettingsBelowUpdate: 'settings.below.update',
  SettingsBelowDelete: 'settings.below.delete',
  EventsRead: 'events.read',
  EventsRetry: 'events.retry',
  AuditRead: 'audit.read',
  SecurityGrantsRead: 'security.grants.read',
  SecurityGrantsCreate: 'security.grants.create',
  SecurityGrantsDelete: 'security.grants.delete',
  SecurityGrantsApply: 'security.grants.apply',
} as const;

/**
 * Project Tracker's own keys (GU-113), as in the API's ProjectPermissionKeys. Separate from the framework's
 * list above; a test compares both lists with their definitions.
 */
export const ProjectPermissionKeys = {
  ProjectsRead: 'projects.projects.read',
  ProjectsCreate: 'projects.projects.create',
  ProjectsUpdate: 'projects.projects.update',
  ProjectsDelete: 'projects.projects.delete',
  IssuesRead: 'projects.issues.read',
  IssuesCreate: 'projects.issues.create',
  IssuesUpdate: 'projects.issues.update',
  IssuesDelete: 'projects.issues.delete',
} as const;

export type PermissionKey =
  | (typeof PermissionKeys)[keyof typeof PermissionKeys]
  | (typeof ProjectPermissionKeys)[keyof typeof ProjectPermissionKeys];

/**
 * Whether the session holds the permission in its current tenant. Only for showing or disabling
 * actions: the API checks every request and has rules of its own (the last admin, who may grant
 * Tenant Admin, the escalation guard).
 */
export function can(me: MeDto | null | undefined, key: string): boolean {
  if (!me) {
    return false;
  }
  // An explicit Deny wins (GU-103); the server only lists denies that apply to the session
  if ((me.deniedPermissions ?? []).includes(key)) {
    return false;
  }
  return me.allPermissions === true || (me.permissions ?? []).includes(key);
}

/** `can` for the signed-in session. */
export function useCan(key: string): boolean {
  return can(useSession().me, key);
}

/** The tooltip for an action disabled by a missing permission. */
export function missingPermissionText(key: string): string {
  return `Needs the permission ${key}`;
}

/**
 * "You need the permission auth.members.read to see this page." (or "the permissions a, b"; all of
 * them are needed). Shows the keys until permissions have labels (GU-99).
 */
export function permissionRequiredText(keys: string[], purpose?: string): string {
  const what = keys.length === 1 ? `the permission ${keys[0]}` : `the permissions ${keys.join(', ')}`;
  return `You need ${what}${purpose ? ` to ${purpose}` : ''}.`;
}

/**
 * The text for a refusal of the API's authorization proxy (GU-98): `PERMISSION_REQUIRED` lists the
 * missing keys (all needed), `ROLE_REQUIRED` the roles (any one is enough). Undefined for other errors.
 */
export function refusalText(error: { errorCode: string | null; errors: string[] }): string | undefined {
  if (error.errors.length === 0) {
    return undefined;
  }
  if (error.errorCode === 'PERMISSION_REQUIRED') {
    return permissionRequiredText(error.errors);
  }
  if (error.errorCode === 'ROLE_REQUIRED') {
    return error.errors.length === 1
      ? `You need the role ${error.errors[0]}.`
      : `You need one of the roles ${error.errors.join(', ')}.`;
  }
  return undefined;
}
