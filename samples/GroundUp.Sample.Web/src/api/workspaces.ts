import { apiFetch } from './client';

/** The sample app's workspace (a scope level below Tenant, GU-105). */
export interface WorkspaceDto {
  id: string;
  name: string;
  description: string | null;
}

/** The sample's level key for workspaces (WorkspaceScopeHierarchy.Key). */
export const WORKSPACE_LEVEL = 'workspace';

/**
 * POST /api/workspaces: creates a workspace in the session's organization. The creator becomes its
 * member with the Workspace Admin role (GU-105). Refused for someone who is not a member of the
 * organization (or a System Admin).
 */
export async function createWorkspace(name: string): Promise<WorkspaceDto> {
  return (await apiFetch<WorkspaceDto>('/api/workspaces', { method: 'POST', body: { name, description: null } })).data;
}
