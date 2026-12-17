import { useQuery } from '@tanstack/react-query';
import type { ResolvedScopeDto } from '../../api/types';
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
