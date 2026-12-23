import { afterEach, describe, expect, it, vi } from 'vitest';
import type { AccessGrantDto } from '../../api/accessGrants';
import type { AreaDto } from '../../api/areas';
import { listAssignees } from '../../api/issues';
import { jsonResponse, mockFetch } from '../../api/testing';
import { chipText, filterQuery, formatFilter, parseFilter, type ChoiceFilter } from '../list/listFilters';
import { grantRows, isDeferred, modeText } from './areaGrants';
import { areaPath, areaRows, moveTargets, pickableAreas, subtreeIds } from './areaTree';

const area = (id: string, name: string, parentId: string | null, mayAddIssues = true): AreaDto => ({
  id,
  projectId: 'p1',
  parentId,
  name,
  order: 0,
  mayAddIssues,
});

// The API's order: parents before their children
const areas = [
  area('front', 'Frontend', null),
  area('back', 'Backend', null),
  area('pay', 'Payments', 'back'),
  area('sec', 'Security', null, false),
  area('vuln', 'Vulnerabilities', 'sec', false),
  area('pen', 'Pen tests', 'sec', false),
];

describe('the area tree', () => {
  it('gives each area its depth and path, in the API order', () => {
    expect(areaRows(areas).map((row) => [row.area.id, row.depth, row.path])).toEqual([
      ['front', 0, 'Frontend'],
      ['back', 0, 'Backend'],
      ['pay', 1, 'Backend › Payments'],
      ['sec', 0, 'Security'],
      ['vuln', 1, 'Security › Vulnerabilities'],
      ['pen', 1, 'Security › Pen tests'],
    ]);
    expect(areaPath(areas, 'pen')).toBe('Security › Pen tests');
    expect(areaPath(areas, 'gone')).toBeNull();
    expect(areaPath(areas, null)).toBeNull();
  });

  it('treats an area whose parent is missing as a top area', () => {
    expect(areaRows([area('lost', 'Lost', 'gone')])[0]).toMatchObject({ depth: 0, path: 'Lost' });
  });

  it('never offers to move an area inside itself or one of its own', () => {
    expect([...subtreeIds(areas, 'sec')].sort()).toEqual(['pen', 'sec', 'vuln']);
    expect(moveTargets(areas, 'sec').map((row) => row.area.id)).toEqual(['front', 'back', 'pay']);
  });

  it('offers the areas where issues may be added, and the issue’s own', () => {
    expect(pickableAreas(areas, null).map((row) => row.area.id)).toEqual(['front', 'back', 'pay']);
    expect(pickableAreas(areas, 'pen').map((row) => row.area.id)).toEqual(['front', 'back', 'pay', 'pen']);
  });
});

describe('the grants of an area', () => {
  const grant = (id: string, roleId: string, policyId: string, itemId: string, inherited: boolean): AccessGrantDto => ({
    id,
    itemType: 'Area',
    itemId,
    scopeId: 'p1',
    roleId,
    policyId,
    inherited,
  });
  const roles = new Map([
    ['r-sec', 'Security team'],
    ['r-dev', 'Developer'],
  ]);
  const policies = new Map([
    ['p-worker', 'Issue worker'],
    ['p-noupdate', 'No update'],
  ]);

  it('lists its own first, then those from above with their area, by role and policy', () => {
    const rows = grantRows(
      [grant('g1', 'r-sec', 'p-worker', 'sec', true), grant('g2', 'r-sec', 'p-noupdate', 'pen', false), grant('g3', 'r-dev', 'p-worker', 'sec', true)],
      areas,
      roles,
      policies,
    );
    expect(rows.map((row) => [row.role, row.policy, row.from, row.inherited])).toEqual([
      ['Security team', 'No update', 'This area', false],
      ['Developer', 'Issue worker', 'Security', true],
      ['Security team', 'Issue worker', 'Security', true],
    ]);
  });

  it('still shows a grant whose role or policy is gone, so it can be revoked', () => {
    expect(grantRows([grant('g1', 'r-gone', 'p-gone', 'pen', false)], areas, roles, policies)[0]).toMatchObject({ role: 'Unknown', policy: 'Unknown' });
  });

  it('describes the mode and recompute settings', () => {
    expect(modeText('Explicit')).toMatch(/^Explicit/);
    expect(modeText('implied')).toMatch(/^Implied/);
    expect(modeText('Off')).toMatch(/^Off/);
    expect(modeText(undefined)).toMatch(/^Explicit/);
    expect(isDeferred('Deferred')).toBe(true);
    expect(isDeferred('Immediate')).toBe(false);
    expect(isDeferred(null)).toBe(false);
  });
});

describe('the Area filter', () => {
  const filter: ChoiceFilter = { kind: 'choice', param: 'area', field: 'areaId', label: 'Area', none: 'No area' };
  const id = '0193f1a2-0000-7000-8000-000000000001';

  it('keeps ids and none from the address, and drops anything else', () => {
    expect(parseFilter(filter, `none,${id.toUpperCase()}`)).toEqual(['none', id]);
    expect(parseFilter(filter, 'Frontend')).toBeUndefined();
    expect(formatFilter(filter, ['none', id])).toBe(`none,${id}`);
  });

  it('asks for none as an empty value', () => {
    expect(filterQuery([filter], { area: ['none', id] })).toEqual([
      ['multiValueFilters[areaId]', ''],
      ['multiValueFilters[areaId]', id],
    ]);
  });

  it('names the areas in its chip', () => {
    expect(chipText(filter, ['none', id], new Map([[id, 'Payments']]))).toBe('Area: No area, Payments');
    expect(chipText(filter, ['other'], new Map())).toBe('Area: Removed');
  });
});

describe('listAssignees', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('asks for the people who could see an issue in the area', async () => {
    const people = [{ userId: 'u1', displayName: 'Sam' }];
    const mock = mockFetch({
      '/api/projects/p1/assignees?areaId=a1&pageNumber=1&pageSize=20&searchTerm=sa': [
        () => jsonResponse(200, { data: people, success: true, message: 'Success', statusCode: 200 }),
      ],
    });

    expect(await listAssignees('p1', 'a1', ' sa ')).toEqual(people);
    expect(mock).toHaveBeenCalledOnce();
  });
});
