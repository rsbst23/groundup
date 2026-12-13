import { apiFetch } from './client';
import { pagedPath, type PaginatedData } from './paging';
import { segment, withQuery } from './query';
import type { ScopeItemDto, ScopeLevelDto, ScopeTreeNodeDto } from './types';

/** GET /api/scopes/levels (GU-105): the registered levels, in display order. Signed in. */
export async function getScopeLevels(signal?: AbortSignal): Promise<ScopeLevelDto[]> {
  return (await apiFetch<ScopeLevelDto[]>('/api/scopes/levels', { signal })).data ?? [];
}

/**
 * GET /api/scopes/tree (GU-105): the scopes the caller is a member of and the current scope, each with
 * the scopes above it; a System Admin gets System. Branches load with {@link listScopeChildren}.
 */
export async function getScopeTree(signal?: AbortSignal): Promise<ScopeTreeNodeDto[]> {
  return (await apiFetch<ScopeTreeNodeDto[]>('/api/scopes/tree', { signal })).data ?? [];
}

/**
 * GET /api/scopes/tree/search?q= (GU-105): up to 20 scopes the caller may enter whose name contains
 * `term` (at least 2 characters), each with the scopes above it.
 */
export async function searchScopeTree(term: string, signal?: AbortSignal): Promise<ScopeTreeNodeDto[]> {
  return (await apiFetch<ScopeTreeNodeDto[]>(withQuery('/api/scopes/tree/search', { q: term }), { signal })).data ?? [];
}

/**
 * GET /api/scopes/{levelKey}/{scopeId}/children?level= (GU-105): the scopes of one level directly
 * under a scope, by name. Everything for someone who may manage below the parent, else the ones the
 * caller is a member of.
 */
export async function listScopeChildren(
  parent: { levelKey: string; scopeId: string },
  childLevelKey: string,
  page = 1,
  pageSize = 100,
  signal?: AbortSignal,
): Promise<PaginatedData<ScopeItemDto>> {
  const base = pagedPath(`/api/scopes/${segment(parent.levelKey)}/${segment(parent.scopeId)}/children`, page, pageSize);
  return (await apiFetch<PaginatedData<ScopeItemDto>>(`${base}&level=${encodeURIComponent(childLevelKey)}`, { signal })).data;
}
