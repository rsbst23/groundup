import { describe, expect, it } from 'vitest';
import type { ImplicitRoleDto, SessionScopeDto, TenantRoleDto } from '../../api/types';
import { accessText, implicitRoleChoices, implicitRoleParent, removedNotice } from './scopeAccessQuery';

function role(overrides: Partial<TenantRoleDto>): TenantRoleDto {
  return {
    id: 'r',
    name: 'Role',
    description: null,
    roleType: 2,
    tenantId: 't',
    isSystem: false,
    isDefault: false,
    policyCount: 1,
    activeMemberCount: 0,
    pendingMemberCount: 0,
    assignableLevelKey: 'workspace',
    ...overrides,
  };
}

const implicitViewer: ImplicitRoleDto = {
  roleId: 'viewer',
  roleName: 'Viewer',
  ownerLevelKey: 'tenant',
  ownerScopeId: 'acme',
  ownerName: 'Acme',
  parentLevelKey: 'tenant',
  parentScopeId: 'acme',
  parentName: 'Acme',
};

function scope(chain: SessionScopeDto['chain']): SessionScopeDto {
  return { levelKey: 'workspace', scopeId: 'beta', name: 'Beta', chain };
}

describe('implicitRoleParent', () => {
  it('is the scope directly above, when it is below System', () => {
    expect(
      implicitRoleParent(scope([{ levelKey: 'tenant', scopeId: 'acme', name: 'Acme' }, { levelKey: 'system', scopeId: 's', name: 'System' }])),
    ).toEqual({ levelKey: 'tenant', scopeId: 'acme', name: 'Acme' });
  });
  it('is null for a top-level organization, System, and no scope', () => {
    expect(implicitRoleParent(scope([{ levelKey: 'system', scopeId: 's', name: 'System' }]))).toBeNull();
    expect(implicitRoleParent(scope([]))).toBeNull();
    expect(implicitRoleParent(null)).toBeNull();
  });
});

describe('implicitRoleChoices', () => {
  it('keeps the roles assignable at this level that are not built in, by name', () => {
    const choices = implicitRoleChoices(
      [
        role({ id: 'e', name: 'Editor' }),
        role({ id: 'a', name: 'Workspace Admin', isSystem: true }),
        role({ id: 't', name: 'Org Viewer', assignableLevelKey: 'tenant' }),
        role({ id: 'v', name: 'Viewer' }),
      ],
      'workspace',
    );
    expect(choices.map((r) => r.id)).toEqual(['e', 'v']);
  });
});

describe('accessText', () => {
  it('says who gets in and as what', () => {
    expect(accessText(implicitViewer, 'Acme', 'Beta')).toBe(
      'Every member of Acme has the Viewer role in Beta, without being listed on Members.',
    );
  });
  it('says private when there is no role', () => {
    expect(accessText(null, 'Acme', 'Alpha')).toBe(
      "Private: only the people on Alpha's Members page, and the Admins of Acme and above, can open Alpha.",
    );
  });
});

describe('removedNotice', () => {
  const beta = { name: 'Beta', chain: [{ name: 'Acme' }] };
  it('explains that a removed person can still open the scope', () => {
    expect(removedNotice('Cat', beta, true)).toBe(
      'Cat is no longer a member of Beta, but can still open it as a member of Acme (see Access).',
    );
  });
  it('is null when they keep nothing', () => {
    expect(removedNotice('Bob', beta, false)).toBeNull();
  });
});
