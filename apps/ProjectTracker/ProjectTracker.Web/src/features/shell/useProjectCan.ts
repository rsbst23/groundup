import { useQuery } from '@tanstack/react-query';
import type { ResolvedScopeDto } from '../../api/types';
import { PROJECT_LEVEL } from '../../routing/addresses';
import { can, PermissionKeys } from '../access/permissions';
import { scopeKey } from '../scopes/scopeTree';
import { sessionQueryOptions, useSession } from '../session/sessionQuery';

/**
 * Whether the person may do something to a project with `key` (GU-113): they hold it in the project, or
 * they may delegate in the organization (`auth.scopes.delegate`, which could give them a role in the
 * project anyway; the API applies the same rule). For showing or disabling actions; the API decides.
 * `inProject` is true when the tab is in the project, so the session is the project's.
 */
export function useProjectCan(project: ResolvedScopeDto, organization: ResolvedScopeDto, key: string): boolean {
  const { me } = useSession();
  const inProject = me?.scope?.scopeId === project.scope.scopeId;
  const organizationSession = useQuery(sessionQueryOptions(scopeKey(organization.scope)));
  return (inProject && can(me, key)) || can(organizationSession.data ?? null, PermissionKeys.ScopesDelegate);
}

/**
 * The same rule for a project the tab is not in (GU-92, the Create dialog): its session is loaded in the project.
 * Undefined while that is loading; false when the project's session cannot be loaded.
 */
export function useCanInProject(projectId: string | null, organization: ResolvedScopeDto, key: string): boolean | undefined {
  const projectSession = useQuery({ ...sessionQueryOptions(projectId ? `${PROJECT_LEVEL}:${projectId}` : null), enabled: projectId !== null });
  const organizationSession = useQuery(sessionQueryOptions(scopeKey(organization.scope)));
  if (can(organizationSession.data ?? null, PermissionKeys.ScopesDelegate)) {
    return true;
  }
  if (projectId === null || projectSession.isError) {
    return false;
  }
  return projectSession.isSuccess ? can(projectSession.data, key) : undefined;
}
