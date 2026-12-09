import { describe, expect, it } from 'vitest';
import type { ScopeLevelDto, ScopeTreeNodeDto } from '../../api/types';
import { ancestorKeys, childLevels, childNodes, mergeNodes, scopeKey, sessionPath, visibleRows } from './scopeTree';

const node = (levelKey: string, scopeId: string, name: string, parent: [string, string] | null, canEnter = true): ScopeTreeNodeDto => ({
  levelKey,
  scopeId,
  name,
  parentLevelKey: parent?.[0] ?? null,
  parentScopeId: parent?.[1] ?? null,
  canEnter,
});

const system = node('system', 's', 'System', null, false);
const acme = node('tenant', 'a', 'Acme', ['system', 's']);
const west = node('tenant', 'w', 'Acme West', ['tenant', 'a']);
const caseB = node('workspace', 'c2', 'Case B', ['tenant', 'w']);
const caseA = node('workspace', 'c1', 'case a', ['tenant', 'w']);

const level = (id: string, key: string, parentLevelId: string | null, allowsNesting = false, displayOrder = 0): ScopeLevelDto => ({
  id,
  key,
  name: key,
  description: null,
  parentLevelId,
  inheritsRoles: true,
  allowsNesting,
  displayOrder,
  membershipRule: 0,
});

describe('scope tree', () => {
  it('lists open branches top down, children by name, and hides closed ones', () => {
    const nodes = mergeNodes(new Map(), [caseB, west, system, acme, caseA]);

    const all = visibleRows(nodes, new Set(['system:s', 'tenant:a', 'tenant:w']));
    const closed = visibleRows(nodes, new Set(['system:s']));

    expect(all.map((r) => [r.node.name, r.depth])).toEqual([
      ['System', 0],
      ['Acme', 1],
      ['Acme West', 2],
      ['case a', 3],
      ['Case B', 3],
    ]);
    expect(closed.map((r) => r.node.name)).toEqual(['System', 'Acme']);
  });

  it('treats a node whose parent is not loaded as a root', () => {
    const rows = visibleRows(mergeNodes(new Map(), [west, caseA]), new Set(['tenant:w']));

    expect(rows.map((r) => [r.node.name, r.depth])).toEqual([
      ['Acme West', 0],
      ['case a', 1],
    ]);
  });

  it('keeps canEnter once any source says so', () => {
    const first = mergeNodes(new Map(), [node('tenant', 'a', 'Acme', ['system', 's'], true)]);
    const merged = mergeNodes(first, [node('tenant', 'a', 'Acme', ['system', 's'], false)]);

    expect(merged.get('tenant:a')?.canEnter).toBe(true);
  });

  it('finds the keys above a scope, to open the path to it', () => {
    const nodes = mergeNodes(new Map(), [system, acme, west, caseA]);

    expect(ancestorKeys(nodes, scopeKey(caseA))).toEqual(['tenant:w', 'tenant:a', 'system:s']);
    expect(ancestorKeys(nodes, 'workspace:unknown')).toEqual([]);
  });

  it('turns loaded children into enterable nodes under their parent', () => {
    expect(childNodes(west, [{ levelKey: 'workspace', scopeId: 'c9', name: 'Case 9' }])).toEqual([
      node('workspace', 'c9', 'Case 9', ['tenant', 'w']),
    ]);
  });

  it('finds the levels under a level, with itself when it nests, in display order', () => {
    const levels = [
      level('L0', 'system', null),
      level('L2', 'workspace', 'L1', false, 2),
      level('L1', 'tenant', 'L0', true, 1),
    ];

    expect(childLevels(levels, 'system').map((l) => l.key)).toEqual(['tenant']);
    expect(childLevels(levels, 'tenant').map((l) => l.key)).toEqual(['tenant', 'workspace']);
    expect(childLevels(levels, 'workspace')).toEqual([]);
    expect(childLevels(levels, 'unknown')).toEqual([]);
  });

  it('shows the session path top down, without System unless it is the current scope', () => {
    const chain = [
      { levelKey: 'tenant', scopeId: 'w', name: 'Acme West' },
      { levelKey: 'tenant', scopeId: 'a', name: 'Acme' },
      { levelKey: 'system', scopeId: 's', name: 'System' },
    ];

    expect(sessionPath({ levelKey: 'workspace', scopeId: 'c1', name: 'Case 1', chain }).map((p) => p.name)).toEqual([
      'Acme',
      'Acme West',
      'Case 1',
    ]);
    expect(sessionPath({ levelKey: 'system', scopeId: 's', name: 'System', chain: [] }).map((p) => p.name)).toEqual(['System']);
  });
});
