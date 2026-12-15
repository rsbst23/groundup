import { describe, expect, it } from 'vitest';
import type { ScopeLevelDto } from '../../api/types';
import { notInheritedText } from './scopeAccessText';

const level = (key: string, name: string, inheritsRoles: boolean): ScopeLevelDto => ({
  id: key,
  key,
  name,
  description: null,
  parentLevelId: null,
  inheritsRoles,
  allowsNesting: false,
  displayOrder: 0,
  membershipRule: 0,
});

const levels = [level('system', 'System', false), level('tenant', 'Tenant', true), level('workspace', 'Workspace', false)];
const system = { levelKey: 'system', scopeId: 's', name: 'System' };
const acme = { levelKey: 'tenant', scopeId: 'a', name: 'Acme' };
const viewerFromAcme = {
  roleId: 'r',
  roleName: 'Viewer',
  ownerLevelKey: 'tenant',
  ownerScopeId: 'a',
  ownerName: 'Acme',
  parentLevelKey: 'tenant',
  parentScopeId: 'a',
  parentName: 'Acme',
};

describe('why roles above do not help (GU-105)', () => {
  it('explains it at a level that does not inherit roles', () => {
    const text = notInheritedText({ levelKey: 'workspace', scopeId: 'c', name: 'Case 1', chain: [acme, system] }, levels);

    expect(text).toContain('roles you hold in Acme do not count in Case 1');
    expect(text).toContain('ask for a role in this workspace');
  });

  it('names the implicit role and the missing permission (GU-116)', () => {
    const text = notInheritedText(
      { levelKey: 'workspace', scopeId: 'b', name: 'Beta', chain: [acme, system], implicitRole: viewerFromAcme },
      levels,
      ['auth.members.read'],
    );
    expect(text).toBe(
      'You have the Viewer role in Beta as a member of Acme. It does not include auth.members.read. For more, ask for a role in this workspace.',
    );
  });

  it('names the implicit role at a level that inherits too', () => {
    const text = notInheritedText({ ...acme, scopeId: 'w', name: 'Acme West', chain: [acme, system], implicitRole: viewerFromAcme }, levels);
    expect(text).toBe('You have the Viewer role in Acme West as a member of Acme. For more, ask for a role in this tenant.');
  });

  it('says nothing at a level that inherits, or at System', () => {
    expect(notInheritedText({ ...acme, chain: [system] }, levels)).toBeNull();
    expect(notInheritedText({ ...system, chain: [] }, levels)).toBeNull();
  });
});
