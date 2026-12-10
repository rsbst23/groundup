import type { ScopeItemDto, ScopeLevelDto, ScopeTreeNodeDto } from '../../api/types';

/** A scope's key in the tree: `{levelKey}:{scopeId}` (the shape of the token's scp claim). */
export function scopeKey(scope: { levelKey: string; scopeId: string }): string {
  return `${scope.levelKey}:${scope.scopeId}`;
}

/** The parent's key of a tree node, or null for System. */
export function parentKey(node: ScopeTreeNodeDto): string | null {
  return node.parentLevelKey && node.parentScopeId ? `${node.parentLevelKey}:${node.parentScopeId}` : null;
}

/**
 * Merges nodes into a tree's nodes by key. A node seen again keeps `canEnter` true once any source
 * says so (the tree endpoint and the children endpoint answer the same rule).
 */
export function mergeNodes(
  into: ReadonlyMap<string, ScopeTreeNodeDto>,
  nodes: readonly ScopeTreeNodeDto[],
): Map<string, ScopeTreeNodeDto> {
  const merged = new Map(into);
  for (const node of nodes) {
    const key = scopeKey(node);
    const known = merged.get(key);
    merged.set(key, known ? { ...node, canEnter: known.canEnter || node.canEnter } : node);
  }
  return merged;
}

/**
 * Children loaded for a branch as tree nodes. The children endpoint lists only scopes the caller may
 * enter (all of them for someone who manages below, else their memberships), so each is enterable.
 */
export function childNodes(parent: ScopeTreeNodeDto, children: readonly ScopeItemDto[]): ScopeTreeNodeDto[] {
  return children.map((child) => ({
    ...child,
    parentLevelKey: parent.levelKey,
    parentScopeId: parent.scopeId,
    canEnter: true,
  }));
}

/** The levels a scope of `levelKey` can have children at: the levels under it, and itself when it nests. */
export function childLevels(levels: readonly ScopeLevelDto[], levelKey: string): ScopeLevelDto[] {
  const level = levels.find((l) => l.key === levelKey);
  if (!level) {
    return [];
  }
  return levels
    .filter((l) => l.parentLevelId === level.id || (l.id === level.id && l.allowsNesting))
    .sort((a, b) => a.displayOrder - b.displayOrder);
}

/** One visible row of the tree: the node and how deep it sits (System is 0). */
export interface TreeRow {
  node: ScopeTreeNodeDto;
  depth: number;
  key: string;
}

/**
 * The rows to show, top down: roots first, each followed by its children (by name) when it is open.
 * A node whose parent is not in the tree is a root.
 */
export function visibleRows(nodes: ReadonlyMap<string, ScopeTreeNodeDto>, open: ReadonlySet<string>): TreeRow[] {
  const children = new Map<string | null, ScopeTreeNodeDto[]>();
  for (const node of nodes.values()) {
    const parent = parentKey(node);
    const key = parent !== null && nodes.has(parent) ? parent : null;
    children.set(key, [...(children.get(key) ?? []), node]);
  }
  const byName = (a: ScopeTreeNodeDto, b: ScopeTreeNodeDto) =>
    a.name.localeCompare(b.name, undefined, { sensitivity: 'base' }) || a.scopeId.localeCompare(b.scopeId);
  const rows: TreeRow[] = [];
  const walk = (parent: string | null, depth: number) => {
    for (const node of [...(children.get(parent) ?? [])].sort(byName)) {
      const key = scopeKey(node);
      rows.push({ node, depth, key });
      if (open.has(key)) {
        walk(key, depth + 1);
      }
    }
  };
  walk(null, 0);
  return rows;
}

/** The keys of every node above `key` (to open the path down to the current scope). */
export function ancestorKeys(nodes: ReadonlyMap<string, ScopeTreeNodeDto>, key: string): string[] {
  const keys: string[] = [];
  const seen = new Set<string>([key]);
  let parent = nodes.get(key) ? parentKey(nodes.get(key)!) : null;
  while (parent !== null && nodes.has(parent) && !seen.has(parent)) {
    keys.push(parent);
    seen.add(parent);
    parent = parentKey(nodes.get(parent)!);
  }
  return keys;
}

/**
 * The session scope as a path, top down: `Acme › Acme West › Case 1042`. System is left out unless it
 * is the current scope (it is above everything, and most people cannot enter it).
 */
export function sessionPath(scope: { chain: ScopeItemDto[] } & ScopeItemDto): ScopeItemDto[] {
  const above = [...scope.chain].reverse().filter((s) => s.levelKey !== SYSTEM_LEVEL);
  return above.concat({ levelKey: scope.levelKey, scopeId: scope.scopeId, name: scope.name });
}

/** The System level's key. */
export const SYSTEM_LEVEL = 'system';
