import { apiFetch } from './client';
import { segment } from './query';

/**
 * An area of a project (GU-40): a part of it that holds issues, nested (Backend › Payments). Who may see and change an
 * area's issues is set by its grants (`accessGrants.ts`).
 */
export interface AreaDto {
  id: string;
  projectId: string;
  /** The area it is inside, or null at the top of the project. */
  parentId: string | null;
  name: string;
  /** Its place among the areas with the same parent, from 0. */
  order: number;
  /** Whether the person may create issues in it (the issue form's Area picker). */
  mayAddIssues: boolean;
}

/** What creating or changing an area sends; `order` left out puts it last (on create, or when it moves). */
export interface AreaChanges {
  name: string;
  parentId: string | null;
  order?: number;
}

/** The longest area name (the API's column). */
export const AREA_NAME_MAX = 100;

const base = (projectId: string) => `/api/projects/${segment(projectId)}/areas`;

/** GET /api/projects/{projectId}/areas: the project's areas, parents before their children. Needs projects.issues.read. */
export async function listAreas(projectId: string, signal?: AbortSignal): Promise<AreaDto[]> {
  return (await apiFetch<AreaDto[]>(base(projectId), { signal })).data;
}

/** POST: a new area, at the top or inside `parentId`. Needs projects.projects.update; 409 for a name taken by a sibling. */
export async function createArea(projectId: string, area: AreaChanges): Promise<AreaDto> {
  return (await apiFetch<AreaDto>(base(projectId), { method: 'POST', body: area })).data;
}

/** PUT: renames, reorders or moves an area (with everything inside it); never inside itself. */
export async function updateArea(projectId: string, areaId: string, area: AreaChanges): Promise<AreaDto> {
  return (await apiFetch<AreaDto>(`${base(projectId)}/${segment(areaId)}`, { method: 'PUT', body: area })).data;
}

/** DELETE: an empty area and its grants; 409 `AREA_NOT_EMPTY` while issues or areas are inside it. */
export async function deleteArea(projectId: string, areaId: string): Promise<void> {
  await apiFetch<unknown>(`${base(projectId)}/${segment(areaId)}`, { method: 'DELETE' });
}
