import { queryOptions } from '@tanstack/react-query';
import { listAccessGrants, listPendingAccessChanges } from '../../api/accessGrants';
import { listAreas } from '../../api/areas';
import { PROJECT_LEVEL } from '../../routing/addresses';

/** The item type the grants of an area are stored under (the API's `Container<Area>`). */
export const AREA_ITEM_TYPE = 'Area';

/** The settings of the issues' object-level security (GU-40), per project. */
export const IssueSecuritySettings = {
  Mode: 'security.issue.mode',
  Recompute: 'security.issue.recompute',
} as const;

/** Every areas query; a change to an area invalidates them. */
export const areasKey = ['areas'] as const;

/** Every grants query; a grant, a revoke or an Apply invalidates them. */
export const accessGrantsKey = ['access-grants'] as const;

/** A project's areas, parents before their children. */
export function areasQueryOptions(projectId: string) {
  return queryOptions({
    queryKey: [...areasKey, projectId] as const,
    queryFn: ({ signal }) => listAreas(projectId, signal),
  });
}

/** The grants that count for an area: its own and those inherited from above. */
export function areaGrantsQueryOptions(areaId: string, enabled = true) {
  return queryOptions({
    queryKey: [...accessGrantsKey, AREA_ITEM_TYPE, areaId] as const,
    queryFn: ({ signal }) => listAccessGrants(AREA_ITEM_TYPE, areaId, signal),
    enabled,
  });
}

/** How often the waiting changes reload while some are being applied. */
const APPLYING_REFRESH_MS = 2000;

/** A project's grant changes waiting to be applied (Deferred); reloads while some are being applied. */
export function pendingChangesQueryOptions(projectId: string, enabled = true) {
  return queryOptions({
    queryKey: [...accessGrantsKey, 'pending', projectId] as const,
    queryFn: ({ signal }) => listPendingAccessChanges({ levelKey: PROJECT_LEVEL, scopeId: projectId }, signal),
    enabled,
    refetchInterval: (query) => (query.state.data?.some((change) => change.status === 1) ? APPLYING_REFRESH_MS : false),
  });
}
