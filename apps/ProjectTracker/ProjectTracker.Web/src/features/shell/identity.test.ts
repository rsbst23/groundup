import { describe, expect, it } from 'vitest';
import { identityColors } from '../../theme/tokens';
import { identityColor, personInitials, scopeInitial } from './identity';

describe('identityColor', () => {
  it('identityColor_SameId_SameColor', () => {
    expect(identityColor('01a2a35b-1900-79eb')).toBe(identityColor('01a2a35b-1900-79eb'));
  });

  it('identityColor_AnyId_IsOneOfTheColors', () => {
    for (const id of ['', 'a', 'acme', '01a2a4a2-3c47-77de-8f2f-cc13723ba23c', 'ünïcødé']) {
      expect(identityColors).toContain(identityColor(id));
    }
  });

  it('identityColor_ManyIds_UseSeveralColors', () => {
    const used = new Set(Array.from({ length: 40 }, (_, i) => identityColor(`project-${i}`)));
    expect(used.size).toBeGreaterThan(4);
  });
});

describe('scopeInitial', () => {
  it.each([
    ['Acme', 'A'],
    ['website', 'W'],
    ['  2026 plan', '2'],
    ['élan', 'É'],
    ['', '?'],
    [null, '?'],
    ['—', '?'],
  ])('scopeInitial_%s_Is%s', (name, initial) => {
    expect(scopeInitial(name)).toBe(initial);
  });
});

describe('personInitials', () => {
  it.each([
    ['Ada Admin', 'ada@acme.com', 'AA'],
    ['Ada', 'ada@acme.com', 'A'],
    ['Mary Ann Smith', null, 'MA'],
    [null, 'robertsbeck1979+acme-admin@gmail.com', 'RA'],
    ['', 'leo.park@acme.com', 'LP'],
    [null, null, '?'],
  ])('personInitials_%s_%s_Is%s', (name, email, initials) => {
    expect(personInitials(name, email)).toBe(initials);
  });
});
