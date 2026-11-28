import { PermissionEffect } from '../../api/types';

/**
 * A policy's permissions while they are edited (GU-97d, GU-103): the saved keys with their effect,
 * the unsaved additions (Allow at first), the unsaved removals, and the saved keys whose effect was
 * changed. Pure functions; each returns a new set.
 */
export interface WorkingSet {
  saved: ReadonlyMap<string, PermissionEffect>;
  added: ReadonlyMap<string, PermissionEffect>;
  removed: ReadonlySet<string>;
  /** Saved keys (not removed) whose effect now differs from the saved one. */
  effectChanges: ReadonlyMap<string, PermissionEffect>;
}

/** The row state of a key on the "In this policy" side. */
export type RowState = 'saved' | 'added' | 'removed';

/** A working set with no changes. Plain keys are saved as Allow. */
export function startWorkingSet(saved: Iterable<string | readonly [string, PermissionEffect]>): WorkingSet {
  const map = new Map<string, PermissionEffect>();
  for (const entry of saved) {
    if (typeof entry === 'string') {
      map.set(entry, PermissionEffect.Allow);
    } else {
      map.set(entry[0], entry[1]);
    }
  }
  return { saved: map, added: new Map(), removed: new Set(), effectChanges: new Map() };
}

/** Adds a key as Allow: a removed saved key is restored; a new key becomes an unsaved addition. */
export function addKey(ws: WorkingSet, key: string): WorkingSet {
  if (ws.removed.has(key)) {
    return undoRemoval(ws, key);
  }
  if (ws.saved.has(key) || ws.added.has(key)) {
    return ws;
  }
  return { ...ws, added: new Map([...ws.added, [key, PermissionEffect.Allow]]) };
}

/** Adds several keys (for "Add all shown"). */
export function addKeys(ws: WorkingSet, keys: Iterable<string>): WorkingSet {
  let next = ws;
  for (const key of keys) {
    next = addKey(next, key);
  }
  return next;
}

/** Removes a key: an unsaved addition is dropped; a saved key becomes an unsaved removal. */
export function removeKey(ws: WorkingSet, key: string): WorkingSet {
  if (ws.added.has(key)) {
    const added = new Map(ws.added);
    added.delete(key);
    return { ...ws, added };
  }
  if (!ws.saved.has(key) || ws.removed.has(key)) {
    return ws;
  }
  const effectChanges = new Map(ws.effectChanges);
  effectChanges.delete(key);
  return { ...ws, removed: new Set([...ws.removed, key]), effectChanges };
}

/** Takes a key out of the unsaved removals (with its saved effect). */
export function undoRemoval(ws: WorkingSet, key: string): WorkingSet {
  if (!ws.removed.has(key)) {
    return ws;
  }
  const removed = new Set(ws.removed);
  removed.delete(key);
  return { ...ws, removed };
}

/**
 * Sets a key's effect (GU-103). For a saved key, going back to its saved effect drops the change.
 * A removed or unknown key is left alone.
 */
export function setEffect(ws: WorkingSet, key: string, effect: PermissionEffect): WorkingSet {
  if (ws.added.has(key)) {
    if (ws.added.get(key) === effect) {
      return ws;
    }
    return { ...ws, added: new Map([...ws.added, [key, effect]]) };
  }
  const saved = ws.saved.get(key);
  if (saved === undefined || ws.removed.has(key)) {
    return ws;
  }
  const effectChanges = new Map(ws.effectChanges);
  if (effect === saved) {
    effectChanges.delete(key);
  } else {
    effectChanges.set(key, effect);
  }
  return { ...ws, effectChanges };
}

/** The key's effect if saved now; undefined for a key not in the policy. */
export function effectOf(ws: WorkingSet, key: string): PermissionEffect | undefined {
  if (ws.removed.has(key)) {
    return undefined;
  }
  return ws.added.get(key) ?? ws.effectChanges.get(key) ?? ws.saved.get(key);
}

/** The keys the policy would have if saved now. */
export function currentKeys(ws: WorkingSet): Set<string> {
  const keys = new Set([...ws.saved.keys()].filter((key) => !ws.removed.has(key)));
  for (const key of ws.added.keys()) {
    keys.add(key);
  }
  return keys;
}

/** Whether there is anything to save. */
export function isDirty(ws: WorkingSet): boolean {
  return ws.added.size > 0 || ws.removed.size > 0 || ws.effectChanges.size > 0;
}

/** The unsaved changes, sorted: added keys, removed keys, and keys whose effect changed. */
export function changes(ws: WorkingSet): { added: string[]; removed: string[]; changed: string[] } {
  return {
    added: [...ws.added.keys()].sort(),
    removed: [...ws.removed].sort(),
    changed: [...ws.effectChanges.keys()].sort(),
  };
}

/** How many keys the policy would allow and deny if saved now. */
export function effectCounts(ws: WorkingSet): { allowed: number; denied: number } {
  let allowed = 0;
  let denied = 0;
  for (const key of currentKeys(ws)) {
    if (effectOf(ws, key) === PermissionEffect.Deny) {
      denied++;
    } else {
      allowed++;
    }
  }
  return { allowed, denied };
}

/** The request body for PUT /api/policies/{id}/permissions: allowed and denied keys, sorted. */
export function toRequest(ws: WorkingSet): { permissionKeys: string[]; deniedPermissionKeys: string[] } {
  const permissionKeys: string[] = [];
  const deniedPermissionKeys: string[] = [];
  for (const key of [...currentKeys(ws)].sort()) {
    (effectOf(ws, key) === PermissionEffect.Deny ? deniedPermissionKeys : permissionKeys).push(key);
  }
  return { permissionKeys, deniedPermissionKeys };
}

/**
 * The rows of the "In this policy" side: the current keys and the removed ones, each with its state,
 * its effect (the saved one for a removed key) and whether the effect is an unsaved change.
 */
export function workingRows(ws: WorkingSet): { key: string; state: RowState; effect: PermissionEffect; effectChanged: boolean }[] {
  return [
    ...[...ws.saved].map(([key, savedEffect]) => ({
      key,
      state: ws.removed.has(key) ? ('removed' as const) : ('saved' as const),
      effect: ws.effectChanges.get(key) ?? savedEffect,
      effectChanged: ws.effectChanges.has(key),
    })),
    ...[...ws.added].map(([key, effect]) => ({ key, state: 'added' as const, effect, effectChanged: false })),
  ];
}
