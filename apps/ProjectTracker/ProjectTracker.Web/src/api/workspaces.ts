import { apiFetch } from './client';
import { withQuery } from './query';

/** The sample app's workspace (a scope level below Tenant, GU-105). */
export interface WorkspaceDto {
  id: string;
  name: string;
  description: string | null;
  /** The project's key (GU-117): 2 to 10 characters, A to Z and 0 to 9, starting with a letter. */
  key?: string | null;
}

/** The sample's level key for workspaces (WorkspaceScopeHierarchy.Key). */
export const WORKSPACE_LEVEL = 'workspace';

/**
 * POST /api/workspaces: creates a workspace in the session's organization. The creator becomes its
 * member with the level's Admin role (Project Admin, GU-105). Refused for someone who is not a member of the
 * organization (or a System Admin).
 */
export async function createWorkspace(name: string, key?: string): Promise<WorkspaceDto> {
  const body = key ? { name, description: null, key } : { name, description: null };
  return (await apiFetch<WorkspaceDto>('/api/workspaces', { method: 'POST', body })).data;
}

/** GET /api/workspaces/key-suggestion (GU-117): a free key for a project with this name in the session's organization. */
export async function suggestWorkspaceKey(name: string, signal?: AbortSignal): Promise<string> {
  return (await apiFetch<string>(withQuery('/api/workspaces/key-suggestion', { name }), { signal })).data;
}
