import { apiFetch } from './client';
import { withQuery } from './query';

/** The sample app's project (a scope level below Tenant, GU-105). */
export interface ProjectDto {
  id: string;
  name: string;
  description: string | null;
  /** The project's key (GU-117): 2 to 10 characters, A to Z and 0 to 9, starting with a letter. */
  key?: string | null;
}


/**
 * POST /api/projects: creates a project in the session's organization. The creator becomes its
 * member with the level's Admin role (Project Admin, GU-105). Refused for someone who is not a member of the
 * organization (or a System Admin).
 */
export async function createProject(name: string, key?: string): Promise<ProjectDto> {
  const body = key ? { name, description: null, key } : { name, description: null };
  return (await apiFetch<ProjectDto>('/api/projects', { method: 'POST', body })).data;
}

/** GET /api/projects/key-suggestion (GU-117): a free key for a project with this name in the session's organization. */
export async function suggestProjectKey(name: string, signal?: AbortSignal): Promise<string> {
  return (await apiFetch<string>(withQuery('/api/projects/key-suggestion', { name }), { signal })).data;
}
