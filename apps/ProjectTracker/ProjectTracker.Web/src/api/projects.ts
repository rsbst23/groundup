import { apiFetch } from './client';
import { pagedPath, type PaginatedData } from './paging';
import { segment, withQuery } from './query';

/** Who in the organization can open a project (GU-113), as the API's ProjectAccessLevel number. */
export const ProjectAccessLevel = { Private: 0, Limited: 1, Open: 2 } as const;
export type ProjectAccessLevel = (typeof ProjectAccessLevel)[keyof typeof ProjectAccessLevel];

/** Project Tracker's project (a scope level below Tenant, GU-105, GU-113). */
export interface ProjectDto {
  id: string;
  name: string;
  description: string | null;
  /** The project's key (GU-117): 2 to 10 characters, A to Z and 0 to 9, starting with a letter. */
  key?: string | null;
  accessLevel?: ProjectAccessLevel;
}

/** What a new project asks for (GU-113). Left-out keys are suggested from the name. */
export interface NewProject {
  name: string;
  key?: string;
  description?: string | null;
  /** Who in the organization can open it; Private when left out. */
  accessLevel?: ProjectAccessLevel;
}

/**
 * POST /api/projects: creates a project in the session's organization. Needs projects.projects.create there
 * (403 PERMISSION_REQUIRED otherwise). The creator becomes its Project Admin (GU-105). 409 PROJECT_NAME_TAKEN
 * or KEY_TAKEN carry the field.
 */
export async function createProject(project: NewProject): Promise<ProjectDto> {
  const body = {
    name: project.name,
    description: project.description ?? null,
    ...(project.key ? { key: project.key } : {}),
    ...(project.accessLevel !== undefined ? { accessLevel: project.accessLevel } : {}),
  };
  return (await apiFetch<ProjectDto>('/api/projects', { method: 'POST', body })).data;
}

/**
 * GET /api/projects (GU-113): the projects the person may open in the session's organization, by name; every
 * project for someone who may manage below the organization. `search` matches the name or the key.
 */
export async function listProjects(page = 1, pageSize = 25, search?: string, signal?: AbortSignal): Promise<PaginatedData<ProjectDto>> {
  const base = pagedPath('/api/projects', page, pageSize);
  const term = search?.trim() ? `&searchTerm=${encodeURIComponent(search.trim())}` : '';
  return (await apiFetch<PaginatedData<ProjectDto>>(`${base}${term}`, { signal })).data;
}

/** GET /api/projects/key-suggestion (GU-117): a free key for a project with this name in the session's organization. */
export async function suggestProjectKey(name: string, signal?: AbortSignal): Promise<string> {
  return (await apiFetch<string>(withQuery('/api/projects/key-suggestion', { name }), { signal })).data;
}

/** What a project's settings change (GU-113). A key or level left out stays as it is. */
export interface ProjectChanges {
  name: string;
  key?: string;
  description?: string | null;
  accessLevel?: ProjectAccessLevel;
}

/** GET /api/projects/{id}: one project. 404 when it does not exist or the person may not read it. */
export async function getProject(id: string, signal?: AbortSignal): Promise<ProjectDto> {
  return (await apiFetch<ProjectDto>(`/api/projects/${segment(id)}`, { signal })).data;
}

/**
 * PUT /api/projects/{id}: name, key, description and access level. Needs projects.projects.update; changing the
 * level also needs the right to give roles in the project. A new key keeps the old one working in addresses.
 * 409 PROJECT_NAME_TAKEN or KEY_TAKEN carry the field.
 */
export async function updateProject(id: string, changes: ProjectChanges): Promise<ProjectDto> {
  const body = {
    id,
    name: changes.name,
    description: changes.description ?? null,
    ...(changes.key ? { key: changes.key } : {}),
    ...(changes.accessLevel !== undefined ? { accessLevel: changes.accessLevel } : {}),
  };
  return (await apiFetch<ProjectDto>(`/api/projects/${segment(id)}`, { method: 'PUT', body })).data;
}

/** DELETE /api/projects/{id}: the project, its members and roles, its implicit role, its keys and its setting values. Needs projects.projects.delete. */
export async function deleteProject(id: string): Promise<void> {
  await apiFetch<unknown>(`/api/projects/${segment(id)}`, { method: 'DELETE' });
}