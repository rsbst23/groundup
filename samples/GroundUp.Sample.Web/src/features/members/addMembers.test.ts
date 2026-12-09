import { describe, expect, it } from 'vitest';
import type { AddableMemberDto, AddMemberOutcomeDto, ScopeLevelDto, TenantRoleDto } from '../../api/types';
import { addHere, addOutcomeSummary, failedOutcomes, toggleAll } from './addMembers';
import { rolesGivenHere, rolesToAdd } from './membersQuery';

const outcome = (userId: string, added: boolean, roleGiven: boolean | null = null): AddMemberOutcomeDto => ({
  userId,
  added,
  roleGiven,
  errorCode: added && roleGiven !== false ? null : 'NOT_A_MEMBER',
  message: null,
});

const candidate = (userId: string): AddableMemberDto => ({
  userId,
  email: `${userId}@test`,
  displayName: userId,
  memberOfLevelKey: 'tenant',
  memberOfScopeId: 't',
  memberOfName: 'Acme',
});

const level = (key: string, membershipRule: 0 | 1 | 2, inheritsRoles = false): ScopeLevelDto => ({
  id: key,
  key,
  name: key,
  description: null,
  parentLevelId: null,
  inheritsRoles,
  allowsNesting: false,
  displayOrder: 0,
  membershipRule,
});

const system = { levelKey: 'system', scopeId: 's', name: 'System' };
const acme = { levelKey: 'tenant', scopeId: 'a', name: 'Acme' };
const west = { levelKey: 'tenant', scopeId: 'w', name: 'Acme West' };

describe('bulk add (GU-105 task 13)', () => {
  it('lists who failed, and sums up', () => {
    const outcomes = [outcome('a', true), outcome('b', false), outcome('c', true, false), outcome('d', true, true)];

    expect(failedOutcomes(outcomes).map((o) => o.userId)).toEqual(['b', 'c']);
    expect(addOutcomeSummary(outcomes)).toBe('3 added. 1 could not be added; 1 did not get the role.');
    expect(addOutcomeSummary([outcome('a', true)])).toBe('1 added.');
  });

  it('selects or clears a page, keeping the people picked on other pages', () => {
    const picked = new Map([['x', candidate('x')]]);

    const all = toggleAll(picked, [candidate('a'), candidate('b')], true);
    const cleared = toggleAll(all, [candidate('a'), candidate('b')], false);

    expect([...all.keys()]).toEqual(['x', 'a', 'b']);
    expect([...cleared.keys()]).toEqual(['x']);
  });

  it('allows adding below an organization, from the scopes the level rule accepts', () => {
    const workspace = { levelKey: 'workspace', scopeId: 'c', name: 'Case 1', chain: [west, acme, system] };

    expect(addHere(workspace, [level('workspace', 0)])).toEqual({ blocked: null, sourceText: 'Acme West, Acme and System' });
    expect(addHere(workspace, [level('workspace', 1)])).toEqual({ blocked: null, sourceText: 'Acme West' });
    expect(addHere(workspace, [level('workspace', 2)]).blocked).toBe('People join Case 1 by invitation.');
  });

  it('refuses adding at System and at the top level', () => {
    expect(addHere({ ...system, chain: [] }, []).blocked).toContain('System members page');
    expect(addHere({ ...acme, chain: [system] }, []).blocked).toContain('invitation or a join link');
  });
});

describe('roles given here', () => {
  const role = (id: string, name: string, assignableLevelKey?: string): TenantRoleDto => ({
    id,
    name,
    description: null,
    roleType: 1,
    tenantId: 't',
    isSystem: false,
    isDefault: false,
    policyCount: 0,
    activeMemberCount: 0,
    pendingMemberCount: 0,
    assignableLevelKey,
  });

  it('offers only the roles given at this level (or without the field), by name', () => {
    const roles = [role('1', 'Reviewer', 'workspace'), role('2', 'Editor', 'tenant'), role('3', 'Auditor')];

    expect(rolesGivenHere(roles, 'tenant').map((r) => r.name)).toEqual(['Auditor', 'Editor']);
    expect(rolesGivenHere(roles, 'workspace').map((r) => r.name)).toEqual(['Auditor', 'Reviewer']);
  });

  it('leaves out the roles the member holds', () => {
    const member = { userId: 'u', email: 'u@test', displayName: 'U', status: 0, roles: [{ roleId: '2', roleName: 'Editor', sources: [0] }] };

    expect(rolesToAdd([role('2', 'Editor', 'tenant'), role('3', 'Auditor', 'tenant')], member, 'tenant').map((r) => r.name)).toEqual([
      'Auditor',
    ]);
  });
});
