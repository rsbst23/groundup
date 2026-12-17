import { useQuery } from '@tanstack/react-query';
import type { ResolvedScopeDto } from '../../api/types';
import { can, ProjectPermissionKeys } from '../access/permissions';
import { scopeKey } from '../scopes/scopeTree';
import { sessionQueryOptions } from '../session/sessionQuery';

/**
 * Whether the person may create projects in the organization (GU-113): the key is checked in the
 * organization's own session, so it is right from a project's page too. False while it loads.
 */
export function useCanCreateProject(organization: ResolvedScopeDto): boolean {
  const session = useQuery(sessionQueryOptions(scopeKey(organization.scope)));
  return can(session.data ?? null, ProjectPermissionKeys.ProjectsCreate);
}
