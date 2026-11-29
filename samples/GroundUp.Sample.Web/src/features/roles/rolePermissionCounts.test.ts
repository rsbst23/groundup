import { describe, expect, it } from 'vitest';
import type { RolePermissionDto } from '../../api/types';
import { policyCountsText, policyEffectCounts } from './rolePermissionCounts';

const row = (key: string, grantedBy: string[], deniedBy: string[] = []): RolePermissionDto => ({
  key,
  name: key,
  module: 'docs',
  grantedBy: grantedBy.map((id) => ({ id, name: id })),
  deniedBy: deniedBy.map((id) => ({ id, name: id })),
});

describe('policy counts on the role page (GU-103)', () => {
  it('counts the keys each policy allows and denies', () => {
    const permissions = [row('docs.read', ['p1', 'p2']), row('docs.write', ['p1'], ['p2']), row('billing.view', [], ['p2'])];

    expect(policyEffectCounts(permissions, 'p1')).toEqual({ allowed: 2, denied: 0 });
    expect(policyEffectCounts(permissions, 'p2')).toEqual({ allowed: 1, denied: 2 });
    expect(policyEffectCounts(permissions, 'p3')).toEqual({ allowed: 0, denied: 0 });
  });

  it('copes with an older API without deniedBy, and with nothing loaded', () => {
    const old = [{ key: 'a', name: 'a', module: 'm', grantedBy: [{ id: 'p1', name: 'P' }] }];

    expect(policyEffectCounts(old, 'p1')).toEqual({ allowed: 1, denied: 0 });
    expect(policyEffectCounts(undefined, 'p1')).toBeUndefined();
  });

  it('writes the counts', () => {
    expect(policyCountsText({ allowed: 3, denied: 1 })).toBe('3 allowed · 1 denied');
    expect(policyCountsText(undefined)).toBe('');
  });
});
