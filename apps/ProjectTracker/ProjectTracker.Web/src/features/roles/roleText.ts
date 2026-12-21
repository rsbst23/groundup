import type { TenantRoleDto } from '../../api/types';

/** The API's limits (CreateRoleDtoValidator, UpdateRoleDtoValidator). */
export const ROLE_NAME_MAX = 200;
export const ROLE_DESCRIPTION_MAX = 1000;

/**
 * The roles that can be the default, by name: the organization's roles except the built-in Tenant Admin. The default
 * role is given in the organization, so a role people receive at another level (Project Member, Project Viewer) is
 * left out (found walking TESTING.md Part 16, GU-69 part 3); an older server that does not say the level keeps them.
 */
export function defaultRoleChoices(roles: TenantRoleDto[]): TenantRoleDto[] {
  return roles
    .filter((r) => !r.isSystem && (r.assignableLevelKey == null || r.assignableLevelKey === 'tenant'))
    .sort((a, b) => a.name.localeCompare(b.name));
}

/** The Policies column: "All" for Tenant Admin (it needs none), otherwise the count. */
export function policiesText(role: TenantRoleDto): string {
  return role.isSystem ? 'All' : String(role.policyCount);
}

/** The default-role line above the table. */
export function defaultRoleText(role: TenantRoleDto | null | undefined): string {
  return role
    ? `Default role: ${role.name}. New members who join by signing in get it.`
    : 'No default role. New members who join by signing in get no role.';
}
