import type { AccessGrantDto } from '../../api/accessGrants';
import type { AreaDto } from '../../api/areas';
import { areaPath } from './areaTree';

/** A grant as the Areas page lists it: the role and policy by name, and where it was made. */
export interface GrantRow {
  id: string;
  role: string;
  policy: string;
  /** "This area", or the path of the area above it was made on. */
  from: string;
  inherited: boolean;
}

/** A name for an id that is not among the loaded ones (a role or policy deleted, or not visible here). */
const UNKNOWN = 'Unknown';

/**
 * The grants of an area as rows (GU-40): its own first, then those inherited from above, each by role then policy
 * name. A grant whose role or policy was deleted still shows, as Unknown, so it can be revoked.
 */
export function grantRows(
  grants: readonly AccessGrantDto[],
  areas: readonly AreaDto[],
  roles: ReadonlyMap<string, string>,
  policies: ReadonlyMap<string, string>,
): GrantRow[] {
  return grants
    .map((grant) => ({
      id: grant.id,
      role: roles.get(grant.roleId) ?? UNKNOWN,
      policy: policies.get(grant.policyId) ?? UNKNOWN,
      from: grant.inherited ? (areaPath(areas, grant.itemId) ?? 'An area above') : 'This area',
      inherited: grant.inherited,
    }))
    .sort((a, b) => Number(a.inherited) - Number(b.inherited) || a.role.localeCompare(b.role) || a.policy.localeCompare(b.policy));
}

/** The words for a mode of the issues' security (the setting's value). */
export function modeText(mode: string | null | undefined): string {
  switch ((mode ?? '').toLowerCase()) {
    case 'off':
      return 'Off: areas do not limit who sees issues';
    case 'implied':
      return 'Implied: everyone who may read the project\'s issues sees an area, unless a grant denies it';
    default:
      return 'Explicit: an area\'s issues are seen only through a grant; issues without an area are seen by all';
  }
}

/** Whether grant changes wait for Apply (the recompute setting's value). */
export function isDeferred(recompute: string | null | undefined): boolean {
  return (recompute ?? '').toLowerCase() === 'deferred';
}
