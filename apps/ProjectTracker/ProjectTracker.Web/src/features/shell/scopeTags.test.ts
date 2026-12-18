import { describe, expect, it } from 'vitest';
import { hasTag, scopeTagLabel } from './scopeTags';

describe('scope labels (GU-69)', () => {
  it('names the labels the API sends', () => {
    expect(scopeTagLabel('enterprise')).toBe('Enterprise');
    expect(scopeTagLabel('provisioning')).toBe('Provisioning');
    expect(scopeTagLabel('something-new')).toBe('something-new');
  });

  it('finds a label', () => {
    expect(hasTag(['enterprise', 'provisioning'], 'provisioning')).toBe(true);
    expect(hasTag(['enterprise'], 'provisioning')).toBe(false);
    expect(hasTag(null, 'enterprise')).toBe(false);
  });
});
