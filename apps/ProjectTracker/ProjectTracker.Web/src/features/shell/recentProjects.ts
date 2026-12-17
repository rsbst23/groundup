import { useSyncExternalStore } from 'react';

/** A project the person opened, as the sidebar shows it (GU-113): enough to link to it. */
export interface RecentProject {
  key: string;
  name: string;
}

/** The sidebar lists this many recent projects, as Jira's does. */
export const MAX_RECENT_PROJECTS = 5;

/** The list with `project` first: an earlier entry with the same key (in any case) is replaced; the list is cut to the most recent. */
export function rememberProject(list: readonly RecentProject[], project: RecentProject): RecentProject[] {
  const key = project.key.toUpperCase();
  return [project, ...list.filter((p) => p.key.toUpperCase() !== key)].slice(0, MAX_RECENT_PROJECTS);
}

/** The list without the project with this key. */
export function forgetProject(list: readonly RecentProject[], key: string): RecentProject[] {
  return list.filter((p) => p.key.toUpperCase() !== key.toUpperCase());
}

/** The stored list; anything that is not a list of {key, name} gives an empty one. */
export function parseRecent(text: string | null): RecentProject[] {
  if (!text) {
    return [];
  }
  try {
    const value: unknown = JSON.parse(text);
    if (!Array.isArray(value)) {
      return [];
    }
    return value
      .filter((p): p is RecentProject => typeof p?.key === 'string' && typeof p?.name === 'string' && p.key !== '')
      .slice(0, MAX_RECENT_PROJECTS);
  } catch {
    return [];
  }
}

/** Where a person's recent projects in an organization are kept in this browser. */
export function recentStorageKey(userId: string, organizationId: string): string {
  return `project-tracker.recent-projects.${userId}.${organizationId}`;
}

// A small store over localStorage, so every sidebar of the tab (and other tabs) sees a change
const listeners = new Set<() => void>();
const snapshots = new Map<string, { raw: string | null; list: RecentProject[] }>();

function storage(): Storage | null {
  try {
    return typeof window === 'undefined' ? null : window.localStorage;
  } catch {
    return null;
  }
}

function snapshot(storageKey: string): RecentProject[] {
  const raw = storage()?.getItem(storageKey) ?? null;
  const cached = snapshots.get(storageKey);
  if (cached && cached.raw === raw) {
    return cached.list;
  }
  const list = parseRecent(raw);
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

function write(storageKey: string, list: readonly RecentProject[]): void {
  try {
    storage()?.setItem(storageKey, JSON.stringify(list));
  } catch {
    // A full or blocked store only loses the list
  }
  listeners.forEach((listener) => listener());
}

/** Puts the project first in the person's recent list for the organization. */
export function recordRecentProject(userId: string, organizationId: string, project: RecentProject): void {
  const storageKey = recentStorageKey(userId, organizationId);
  const current = snapshot(storageKey);
  if (current[0]?.key === project.key && current[0].name === project.name) {
    return;
  }
  write(storageKey, rememberProject(current, project));
}

/** Takes a project out of the person's recent list (it was deleted). */
export function forgetRecentProject(userId: string, organizationId: string, key: string): void {
  const storageKey = recentStorageKey(userId, organizationId);
  const current = snapshot(storageKey);
  const next = forgetProject(current, key);
  if (next.length !== current.length) {
    write(storageKey, next);
  }
}

/** The person's recent projects in the organization, newest first. */
export function useRecentProjects(userId: string | undefined, organizationId: string): RecentProject[] {
  const storageKey = userId ? recentStorageKey(userId, organizationId) : null;
  return useSyncExternalStore(
    subscribe,
    () => (storageKey ? snapshot(storageKey) : EMPTY),
    () => EMPTY,
  );
}

const EMPTY: RecentProject[] = [];
