import { apiFetch } from './client';
import { pagedPath, type PaginatedData } from './paging';
import { segment, withQuery } from './query';
import type { ResolvedScopeDto, ScopeItemDto, ScopeLevelDto, ScopeTreeNodeDto } from './types';

/** What an address names (GU-117): an organization (by slug, or the host's), a scope under it by key, or System. */
export type ScopeAddress =
  | { kind: 'system' }
  | { kind: 'organization'; tenant: string | null }
  | { kind: 'scope'; tenant: string | null; level: string; key: string };

/**
 * GET /api/scopes/resolve (GU-117): the scope an address names, with the scopes above it. A null
 * 	enant is the host's organization. 404 when it does not exist or the caller may not open it (the
 * API does not say which), 400 when the host names no organization, 401 signed out.
 */
export async function resolveScope(address: ScopeAddress, signal?: AbortSignal): Promise<ResolvedScopeDto> {
  const query =
    address.kind === 'system'
      ? { level: 'system' }
      : address.kind === 'organization'
        ? { tenant: address.tenant ?? undefined }
        : { tenant: address.tenant ?? undefined, level: address.level, key: address.key };
  return (await apiFetch<ResolvedScopeDto>(withQuery('/api/scopes/resolve', query), { signal })).data;
}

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
  search?: string,
): Promise<PaginatedData<ScopeItemDto>> {
  const base = pagedPath(`/api/scopes/${segment(parent.levelKey)}/${segment(parent.scopeId)}/children`, page, pageSize);
  // GU-117: a project is found by its name or its key
  const term = search?.trim() ? `&SearchTerm=${encodeURIComponent(search.trim())}` : '';
  return (await apiFetch<PaginatedData<ScopeItemDto>>(`${base}&level=${encodeURIComponent(childLevelKey)}${term}`, { signal })).data;
}
