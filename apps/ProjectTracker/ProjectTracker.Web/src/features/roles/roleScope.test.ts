import { describe, expect, it } from 'vitest';
import type { ScopeLevelDto } from '../../api/types';
import { definedInText, forText, inheritedReason, roleTargetChoices, showsDefaultRole } from './roleScope';

const level = (id: string, key: string, name: string, parentLevelId: string | null, allowsNesting = false, displayOrder = 0): ScopeLevelDto => ({
  id,
  key,
  name,
  description: null,
  parentLevelId,
  inheritsRoles: true,
  allowsNesting,
  displayOrder,
  membershipRule: 0,
});

const levels = [
  level('L0', 'system', 'System', null),
  level('L1', 'tenant', 'Tenant', 'L0', true, 1),
  level('L2', 'project', 'Project', 'L1', false, 2),
];

describe('role scope texts (GU-105)', () => {
  it('says where a role is defined, and why one defined above is read-only', () => {
    expect(definedInText({ isInherited: false, ownerName: 'Acme West' })).toBe('here');
    expect(definedInText({ isInherited: true, ownerName: 'Acme' })).toBe('Acme');
    expect(inheritedReason({ isInherited: false })).toBeNull();
    expect(inheritedReason({ isInherited: true, ownerName: 'Acme' })).toBe('Defined in Acme. Change it there.');
  });

  it('says who a role is for, relative to the current scope', () => {
    expect(forText('tenant', 'tenant', levels)).toBe('People here');
    expect(forText(null, 'tenant', levels)).toBe('People here');
    expect(forText('project', 'tenant', levels)).toBe('Each project');
  });

  it('offers this scope, then each level below it, but not a nested level of its own', () => {
    const scope = { levelKey: 'tenant', scopeId: 'a', name: 'Acme' };

    expect(roleTargetChoices(scope, levels).map((c) => c.levelKey)).toEqual(['tenant', 'project']);
    expect(roleTargetChoices(scope, levels)[0]?.label).toBe('People in Acme');
    expect(roleTargetChoices({ levelKey: 'project', scopeId: 'w', name: 'Case 1' }, levels).map((c) => c.levelKey)).toEqual([
      'project',
    ]);
  });
});

describe('the default role box (GU-113)', () => {
  it('shows at an organization only', () => {
    expect(showsDefaultRole('tenant')).toBe(true);
    expect(showsDefaultRole('project')).toBe(false);
    expect(showsDefaultRole('system')).toBe(false);
  });
});
