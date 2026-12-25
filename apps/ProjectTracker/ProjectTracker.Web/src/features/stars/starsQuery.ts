import { queryOptions, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { ApiError } from '../../api/errors';
import { listStarredProjects, starProject, unstarProject, type StarredProjectDto } from '../../api/stars';

/** Every stars query (GU-122); a star or unstar refreshes them. */
export const starsKey = ['stars'] as const;

/** The person's starred projects in the organization, oldest star first. The organization is in the key (as quick search's). */
export function starredProjectsQueryOptions(organizationId: string) {
  return queryOptions({
    queryKey: [...starsKey, organizationId] as const,
    queryFn: ({ signal }) => listStarredProjects(signal),
  });
}

/** A project as a star needs it. */
export interface StarTarget {
  projectId: string;
  key: string;
  name: string;
}

/** The list with the project starred: added at the end (the newest star), or unchanged when it is already there. */
export function withStar(list: readonly StarredProjectDto[], project: StarTarget, now: Date): StarredProjectDto[] {
  if (list.some((s) => s.projectId === project.projectId)) {
    return [...list];
  }
  return [...list, { ...project, starredAt: now.toISOString() }];
}

/** The list without the project's star. */
export function withoutStar(list: readonly StarredProjectDto[], projectId: string): StarredProjectDto[] {
  return list.filter((s) => s.projectId !== projectId);
}

/** What the person is told when a star cannot be changed: the API's reason (the limit, a project gone), else a retry. */
export function starErrorText(error: unknown): string {
  return error instanceof ApiError && error.status >= 400 && error.status < 500 && error.message ? error.message : 'Could not change the star. Try again.';
}

/** A star or unstar of one project. */
export interface StarChange {
  project: StarTarget;
  /** True to star, false to remove the star. */
  star: boolean;
}

/**
 * Stars and unstars projects (Requirement 2.4): the lists change at once on screen, the old list comes back when the
 * server refuses, and every stars query is asked again after.
 */
export function useToggleStar(organizationId: string) {
  const queryClient = useQueryClient();
  const key = starredProjectsQueryOptions(organizationId).queryKey;
  return useMutation({
    mutationFn: ({ project, star }: StarChange) => (star ? starProject(project.projectId).then(() => undefined) : unstarProject(project.projectId)),
    onMutate: async ({ project, star }: StarChange) => {
      await queryClient.cancelQueries({ queryKey: key });
      const previous = queryClient.getQueryData<StarredProjectDto[]>(key);
      queryClient.setQueryData<StarredProjectDto[]>(key, (list = []) => (star ? withStar(list, project, new Date()) : withoutStar(list, project.projectId)));
      return { previous };
    },
    onError: (_error, _change, context) => {
      queryClient.setQueryData(key, context?.previous);
    },
    onSettled: () => queryClient.invalidateQueries({ queryKey: starsKey }),
  });
}

/** Whether the person starred the project; false while the stars load. */
export function useIsStarred(organizationId: string, projectId: string): boolean {
  const stars = useQuery(starredProjectsQueryOptions(organizationId));
  return stars.data?.some((s) => s.projectId === projectId) ?? false;
}
