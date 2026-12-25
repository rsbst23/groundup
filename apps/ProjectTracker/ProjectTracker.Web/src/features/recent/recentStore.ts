import { useSyncExternalStore } from 'react';

/**
 * Recent projects and issues (GU-113, GU-122), as Jira's Recent: what the person opened lately, kept in this browser per
 * person and organization (Q2). Each is kept by **id**, which never changes, so a project or issue opened under an old
 * key is still one entry. The names are what it was called when opened: the pages show what the server says now where
 * they ask for it.
 */
export interface RecentEntry {
  id: string;
  /** When it was last opened, in ms since 1970; 0 for an entry kept before times were (shown as "earlier"). */
  viewedAt: number;
}

export interface RecentProject extends RecentEntry {
  key: string;
  name: string;
}

export interface RecentIssue extends RecentEntry {
  key: string;
  title: string;
  projectName: string;
}

/** How many of each kind are kept (Requirement 5.2); the sidebar and quick search show 5 of them. */
export const MAX_RECENT = 20;

/** The list with `entry` first: an earlier entry with the same id is replaced; the list is cut to the most recent. */
export function remember<T extends RecentEntry>(list: readonly T[], entry: T): T[] {
  return [entry, ...list.filter((e) => e.id !== entry.id)].slice(0, MAX_RECENT);
}

/** The list without the entry with this id. */
export function forget<T extends RecentEntry>(list: readonly T[], id: string): T[] {
  return list.filter((e) => e.id !== id);
}

const isText = (value: unknown): value is string => typeof value === 'string';

/** A stored project, or null when it is not one (the format before ids is dropped). */
function asProject(value: unknown): RecentProject | null {
  const p = value as Partial<RecentProject> | null;
  if (!p || !isText(p.id) || !isText(p.key) || !isText(p.name) || p.id === '' || p.key === '') {
    return null;
  }
  return { id: p.id, key: p.key, name: p.name, viewedAt: typeof p.viewedAt === 'number' ? p.viewedAt : 0 };
}

/** A stored issue, or null when it is not one. */
function asIssue(value: unknown): RecentIssue | null {
  const i = value as Partial<RecentIssue> | null;
  if (!i || !isText(i.id) || !isText(i.key) || !isText(i.title) || i.id === '' || i.key === '') {
    return null;
  }
  return { id: i.id, key: i.key, title: i.title, projectName: isText(i.projectName) ? i.projectName : '', viewedAt: typeof i.viewedAt === 'number' ? i.viewedAt : 0 };
}

function parse<T>(text: string | null, read: (value: unknown) => T | null): T[] {
  if (!text) {
    return [];
  }
  try {
    const value: unknown = JSON.parse(text);
    return Array.isArray(value) ? value.map(read).filter((e): e is T => e !== null).slice(0, MAX_RECENT) : [];
  } catch {
    return [];
  }
}

/** The stored recent projects; an entry that is not {id, key, name} is dropped. */
export const parseRecentProjects = (text: string | null) => parse(text, asProject);
/** The stored recent issues; an entry that is not {id, key, title} is dropped. */
export const parseRecentIssues = (text: string | null) => parse(text, asIssue);

/** Where a person's recent projects in an organization are kept (unchanged since GU-113, so the list is kept). */
export function recentProjectsKey(userId: string, organizationId: string): string {
  return `project-tracker.recent-projects.${userId}.${organizationId}`;
}

/** Where a person's recent issues in an organization are kept. */
export function recentIssuesKey(userId: string, organizationId: string): string {
  return `project-tracker.recent-issues.${userId}.${organizationId}`;
}

// A small store over localStorage, so every part of the tab (and other tabs) sees a change
const listeners = new Set<() => void>();
const snapshots = new Map<string, { raw: string | null; list: unknown[] }>();

function storage(): Storage | null {
  try {
    return typeof window === 'undefined' ? null : window.localStorage;
  } catch {
    return null;
  }
}

function snapshot<T>(storageKey: string, read: (text: string | null) => T[]): T[] {
  const raw = storage()?.getItem(storageKey) ?? null;
  const cached = snapshots.get(storageKey);
  if (cached && cached.raw === raw) {
    return cached.list as T[];
  }
  const list = read(raw);
  snapshots.set(storageKey, { raw, list });
  return list;
}

function subscribe(listener: () => void): () => void {
  listeners.add(listener);
  window.addEventListener('storage', listener);
  return () => {
    listeners.delete(listener);
    window.removeEventListener('storage', listener);
  };
}

function write(storageKey: string, list: readonly unknown[] | null): void {
  try {
    if (list === null) {
      storage()?.removeItem(storageKey);
    } else {
      storage()?.setItem(storageKey, JSON.stringify(list));
    }
  } catch {
    // A full or blocked store only loses the list
  }
  listeners.forEach((listener) => listener());
}

/** Puts the project first in the person's recent projects for the organization, opened now. */
export function recordRecentProject(userId: string, organizationId: string, project: Omit<RecentProject, 'viewedAt'>, now: number = Date.now()): void {
  const storageKey = recentProjectsKey(userId, organizationId);
  write(storageKey, remember(snapshot(storageKey, parseRecentProjects), { ...project, viewedAt: now }));
}

/** Puts the issue first in the person's recent issues for the organization, opened now. */
export function recordRecentIssue(userId: string, organizationId: string, issue: Omit<RecentIssue, 'viewedAt'>, now: number = Date.now()): void {
  const storageKey = recentIssuesKey(userId, organizationId);
  write(storageKey, remember(snapshot(storageKey, parseRecentIssues), { ...issue, viewedAt: now }));
}

/** Takes a project out of the person's recent projects (it was deleted, or they can no longer open it). */
export function forgetRecentProject(userId: string, organizationId: string, id: string): void {
  const storageKey = recentProjectsKey(userId, organizationId);
  const current = snapshot(storageKey, parseRecentProjects);
  const next = forget(current, id);
  if (next.length !== current.length) {
    write(storageKey, next);
  }
}

/** Takes an issue out of the person's recent issues, by its id or, for one that answers 404 by its key, by its key. */
export function forgetRecentIssue(userId: string, organizationId: string, match: { id?: string; key?: string }): void {
  const storageKey = recentIssuesKey(userId, organizationId);
  const current = snapshot(storageKey, parseRecentIssues);
  const next = current.filter((i) => i.id !== match.id && i.key.toUpperCase() !== match.key?.toUpperCase());
  if (next.length !== current.length) {
    write(storageKey, next);
  }
}

/** Clears both lists for the person in the organization, in this browser (Clear recent, Requirement 6.3). */
export function clearRecent(userId: string, organizationId: string): void {
  write(recentProjectsKey(userId, organizationId), null);
  write(recentIssuesKey(userId, organizationId), null);
}

const EMPTY: never[] = [];

function useRecent<T>(storageKey: string | null, read: (text: string | null) => T[]): T[] {
  return useSyncExternalStore(
    subscribe,
    () => (storageKey ? snapshot(storageKey, read) : EMPTY),
    () => EMPTY,
  );
}

/** The person's recent projects in the organization, newest first. */
export function useRecentProjects(userId: string | undefined, organizationId: string): RecentProject[] {
  return useRecent(userId ? recentProjectsKey(userId, organizationId) : null, parseRecentProjects);
}

/** The person's recent issues in the organization, newest first. */
export function useRecentIssues(userId: string | undefined, organizationId: string): RecentIssue[] {
  return useRecent(userId ? recentIssuesKey(userId, organizationId) : null, parseRecentIssues);
}
