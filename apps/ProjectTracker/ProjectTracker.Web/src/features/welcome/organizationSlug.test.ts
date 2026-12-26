import { describe, expect, it } from 'vitest';
import { organizationSlug } from './organizationSlug';

describe('organizationSlug (as the API makes it)', () => {
  it.each([
    ['Acme', 'acme'],
    ['My Test Org', 'my-test-org'],
    ['  Acme  Corp!! ', 'acme-corp'],
    ['R&D -- Lab', 'r-d-lab'],
    ['already-a-slug', 'already-a-slug'],
    ['Café 42', 'caf-42'],
  ])('%s gives %s', (name, slug) => {
    expect(organizationSlug(name)).toBe(slug);
  });

  it('is org when nothing is left', () => {
    expect(organizationSlug('')).toBe('org');
    expect(organizationSlug('!!!')).toBe('org');
    expect(organizationSlug('---')).toBe('org');
  });
});
