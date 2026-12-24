import type { ListState } from '../features/list/listSearch';
import { apiFetch } from './client';
import { listPath, pagedPath, type ListPathFilters, type PaginatedData } from './paging';
import { segment, withQuery } from './query';

/** An issue's kind, as the API's IssueType number (GU-92). */
export const IssueType = { Task: 0, Bug: 1, Story: 2, Epic: 3 } as const;
export type IssueType = (typeof IssueType)[keyof typeof IssueType];

/** Where an issue is, as the API's IssueStatus number. Any status can follow any other. */
export const IssueStatus = { ToDo: 0, InProgress: 1, Done: 2 } as const;
export type IssueStatus = (typeof IssueStatus)[keyof typeof IssueStatus];

/** How urgent an issue is, as the API's IssuePriority number, highest first. */
export const IssuePriority = { Highest: 0, High: 1, Medium: 2, Low: 3, Lowest: 4 } as const;
export type IssuePriority = (typeof IssuePriority)[keyof typeof IssuePriority];

/** Project Tracker's issue (GU-92). The server sets the key, number, names, reporter and dates. */
export interface IssueDto {
  id: string;
  projectId: string;
  number: number;
  /** The project's area the issue is in, or null (GU-40). */
  areaId: string | null;
  /** The area's name. */
  areaName: string | null;
  /** `WEB-12`, with the project's current key. */
  key: string;
  /** The project's name (GU-92D). */
  projectName: string | null;
  title: string;
  description: string | null;
  type: IssueType;
  status: IssueStatus;
  priority: IssuePriority;
  assigneeId: string | null;
  /** The assignee's name when they were assigned. */
  assigneeName: string | null;
  reporterId: string;
  reporterName: string;
  estimateHours: number | null;
  storyPoints: number | null;
  /** A date without a time, `YYYY-MM-DD`. */
  dueDate: string | null;
  isFlagged: boolean;
  createdAt: string;
  updatedAt: string | null;
}

/** What a request sets on an issue. On create, type, status and priority left out are Task, To Do and Medium. */
export interface IssueChanges {
  title: string;
  description?: string | null;
  type?: IssueType;
  status?: IssueStatus;
  priority?: IssuePriority;
  assigneeId?: string | null;
  /** Left out (or null) the issue is in no area: a save sends the area it should stay in. */
  areaId?: string | null;
  estimateHours?: number | null;
  storyPoints?: number | null;
  dueDate?: string | null;
  isFlagged?: boolean;
}

/** The list's page size (the API caps it at 100). */
export const ISSUE_PAGE_SIZE = 25;

/**
 * GET /api/projects/{projectId}/issues: a page of the project's issues. `q` of the form `WEB-12` or `12` finds that
 * issue, other text searches the title; `status` filters by status. 404 when the person may not read its issues.
 */
export async function listIssues(
  projectId: string,
  state: ListState,
  signal?: AbortSignal,
  columns?: ListPathFilters,
): Promise<PaginatedData<IssueDto>> {
  const path = listPath(`/api/projects/${segment(projectId)}/issues`, state, ISSUE_PAGE_SIZE, columns);
  return (await apiFetch<PaginatedData<IssueDto>>(path, { signal })).data;
}

/**
 * GET /api/issues (GU-92D): a page of the organization's issues assigned to `userId`, from every project the person
 * may read, newest update first. `q` of the form `WEB-12` finds that issue, `12` issue 12 of any project, other text
 * searches the title.
 */
export async function listIssuesAcross(
  state: ListState,
  userId: string,
  signal?: AbortSignal,
  columns?: ListPathFilters,
): Promise<PaginatedData<IssueDto>> {
  const path = `${listPath('/api/issues', state, ISSUE_PAGE_SIZE, columns)}&multiValueFilters%5BassigneeId%5D=${encodeURIComponent(userId)}`;
  return (await apiFetch<PaginatedData<IssueDto>>(path, { signal })).data;
}

/**
 * GET /api/issues with no assignee (GU-169, quick search and the Search results page): a page of the issues of every
 * project the person may read that the search text `q` finds, newest update first. `WEB-12` finds that issue by the
 * project's current key, `12` issue 12 of any project, other text the title. The API answers 400 without a text.
 */
export async function searchIssues(state: ListState, signal?: AbortSignal, columns?: ListPathFilters): Promise<PaginatedData<IssueDto>> {
  return (await apiFetch<PaginatedData<IssueDto>>(listPath('/api/issues', state, ISSUE_PAGE_SIZE, columns), { signal })).data;
}

/** GET /api/issues/{key}: one issue by its key, in any case or with an old project key; it carries the current key. */
export async function getIssue(key: string, signal?: AbortSignal): Promise<IssueDto> {
  return (await apiFetch<IssueDto>(`/api/issues/${segment(key)}`, { signal })).data;
}

/** POST /api/projects/{projectId}/issues: creates an issue with the project's next number. Needs projects.issues.create. */
export async function createIssue(projectId: string, issue: IssueChanges): Promise<IssueDto> {
  return (await apiFetch<IssueDto>(`/api/projects/${segment(projectId)}/issues`, { method: 'POST', body: issue })).data;
}

/**
 * PUT /api/issues/{key}: changes the issue's fields; type, status and priority left out stay. Needs
 * projects.issues.update. A new assignee must be a member of the project (a field error on assigneeId).
 */
export async function updateIssue(key: string, changes: IssueChanges): Promise<IssueDto> {
  return (await apiFetch<IssueDto>(`/api/issues/${segment(key)}`, { method: 'PUT', body: changes })).data;
}

/** DELETE /api/issues/{key}: hides the issue everywhere; its number is not given again. Needs projects.issues.delete. */
export async function deleteIssue(key: string): Promise<void> {
  await apiFetch<unknown>(`/api/issues/${segment(key)}`, { method: 'DELETE' });
}

/** Someone who can be assigned: an Active explicit member of the scope (no email). */
export interface ScopePersonDto {
  userId: string;
  displayName: string;
}

/**
 * GET /api/scopes/{levelKey}/{scopeId}/people (GU-92, the framework's): the scope's members by name, searched by
 * name. For anyone who may open the scope; 404 otherwise.
 */
export async function listScopePeople(
  scope: { levelKey: string; scopeId: string },
  search: string,
  pageSize = 20,
  signal?: AbortSignal,
): Promise<PaginatedData<ScopePersonDto>> {
  const base = pagedPath(`/api/scopes/${segment(scope.levelKey)}/${segment(scope.scopeId)}/people`, 1, pageSize);
  const term = search.trim() ? `&searchTerm=${encodeURIComponent(search.trim())}` : '';
  return (await apiFetch<PaginatedData<ScopePersonDto>>(`${base}${term}`, { signal })).data;
}

/** The scope's people with these ids (GU-92B: the names a filter chip shows); someone no longer a member is left out. */
export async function listScopePeopleByIds(
  scope: { levelKey: string; scopeId: string },
  ids: readonly string[],
  signal?: AbortSignal,
): Promise<ScopePersonDto[]> {
  const path = withQuery(`/api/scopes/${segment(scope.levelKey)}/${segment(scope.scopeId)}/people`, {
    pageNumber: 1,
    pageSize: 100,
    'multiValueFilters[userId]': ids,
  });
  return (await apiFetch<PaginatedData<ScopePersonDto>>(path, { signal })).data.items;
}

/**
 * GET /api/projects/{projectId}/assignees (GU-40): the project's members an issue in `areaId` (or without an area) can
 * be assigned to, searched by name: those who could not see it there are left out. One page; it may hold fewer than
 * `pageSize`.
 */
export async function listAssignees(
  projectId: string,
  areaId: string | null,
  search: string,
  pageSize = 20,
  signal?: AbortSignal,
): Promise<ScopePersonDto[]> {
  const path = withQuery(`/api/projects/${segment(projectId)}/assignees`, {
    areaId: areaId ?? undefined,
    pageNumber: 1,
    pageSize,
    searchTerm: search.trim() || undefined,
  });
  return (await apiFetch<ScopePersonDto[]>(path, { signal })).data;
}
