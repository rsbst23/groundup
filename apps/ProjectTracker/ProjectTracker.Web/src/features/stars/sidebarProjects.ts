/** A project as the sidebar's Projects list needs it. */
export interface SidebarProjectRef {
  id: string;
  key: string;
  name: string;
}

/** One row of the sidebar's Projects list. */
export interface SidebarProjectRow {
  project: SidebarProjectRef;
  starred: boolean;
}

/** How many projects the sidebar shows (as Jira's, and as recent projects did). */
export const SIDEBAR_PROJECTS = 5;

/**
 * The sidebar's Projects list (GU-122, Requirement 3), as Jira's menus: the starred projects first, in their order, then
 * the recent ones that are not starred, in theirs, `limit` in all.
 */
export function sidebarProjects(
  starred: readonly SidebarProjectRef[],
  recent: readonly SidebarProjectRef[],
  limit: number = SIDEBAR_PROJECTS,
): SidebarProjectRow[] {
  const starredIds = new Set(starred.map((p) => p.id));
  return [
    ...starred.map((project) => ({ project, starred: true })),
    ...recent.filter((p) => !starredIds.has(p.id)).map((project) => ({ project, starred: false })),
  ].slice(0, Math.max(0, limit));
}
