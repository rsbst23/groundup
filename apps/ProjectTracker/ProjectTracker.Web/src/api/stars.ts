import { apiFetch } from './client';
import { segment } from './query';

/** A project the person starred (GU-122): its key and name as they are now, and when it was starred (ISO, UTC). */
export interface StarredProjectDto {
  projectId: string;
  key: string;
  name: string;
  starredAt: string;
}

/** GET /api/stars/projects: the person's starred projects they may open in the organization, oldest star first. */
export async function listStarredProjects(signal?: AbortSignal): Promise<StarredProjectDto[]> {
  return (await apiFetch<StarredProjectDto[]>('/api/stars/projects', { signal })).data;
}

/**
 * PUT /api/stars/projects/{id}: stars the project; starring it again changes nothing. 404 when the project is gone or
 * closed to the person; 400 STAR_LIMIT_REACHED past 100 stars.
 */
export async function starProject(projectId: string): Promise<StarredProjectDto> {
  return (await apiFetch<StarredProjectDto>(`/api/stars/projects/${segment(projectId)}`, { method: 'PUT' })).data;
}

/** DELETE /api/stars/projects/{id}: removes the person's star; none is not an error. */
export async function unstarProject(projectId: string): Promise<void> {
  await apiFetch<unknown>(`/api/stars/projects/${segment(projectId)}`, { method: 'DELETE' });
}
