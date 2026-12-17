import { keepPreviousData, queryOptions } from '@tanstack/react-query';
import { getProject, listProjects } from '../../api/projects';

/** Every projects query (GU-113): the lists of the sidebar, the Projects page and the first screen. A create, change or delete invalidates all of them. */
export const projectsKey = ['projects'] as const;

/** One project, for its settings page. */
export function projectQueryOptions(id: string) {
  return queryOptions({
    queryKey: [...projectsKey, 'one', id] as const,
    queryFn: ({ signal }) => getProject(id, signal),
  });
}

/** One page of the projects the person may open in the organization, found by name or key. */
export function projectsPageQueryOptions(organizationId: string, page: number, pageSize: number, search: string) {
  return queryOptions({
    queryKey: [...projectsKey, organizationId, page, pageSize, search] as const,
    queryFn: ({ signal }) => listProjects(page, pageSize, search, signal),
    placeholderData: keepPreviousData,
  });
}
