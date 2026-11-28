import type { RolePermissionDto } from '../../api/types';

/**
 * How many keys one of the role's policies allows and denies (GU-103), from the role's permissions
 * (each key lists the policies allowing it and those denying it). Undefined until they are loaded.
 */
export function policyEffectCounts(
  permissions: RolePermissionDto[] | undefined,
  policyId: string,
): { allowed: number; denied: number } | undefined {
  if (!permissions) {
    return undefined;
  }
  let allowed = 0;
  let denied = 0;
  for (const permission of permissions) {
    if (permission.grantedBy.some((p) => p.id === policyId)) {
      allowed++;
    }
    if ((permission.deniedBy ?? []).some((p) => p.id === policyId)) {
      denied++;
    }
  }
  return { allowed, denied };
}

/** "3 allowed · 1 denied", or an empty string while loading. */
export function policyCountsText(counts: { allowed: number; denied: number } | undefined): string {
  return counts ? `${counts.allowed} allowed · ${counts.denied} denied` : '';
}
