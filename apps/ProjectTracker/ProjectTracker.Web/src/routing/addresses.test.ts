import { afterEach, describe, expect, it } from 'vitest';
import { canonicalPathname, getHostSlug, HOST_ORGANIZATION, rewriteInput, rewriteOutput, scopeHref, setHostSlug } from './addresses';
import { withSegment } from '../features/scopes/resolveAddress';

const at = (path: string) => new URL(path, 'http://acme.localhost:5173');

const system = { levelKey: 'system', key: null };
const acme = { levelKey: 'tenant', key: 'acme' };
const web = { levelKey: 'project', key: 'WEB' };

describe('the router rewrite (GU-117)', () => {
  afterEach(() => setHostSlug(null));

  it('puts the placeholder before an organization page word', () => {
    expect(rewriteInput(at('/projects/WEB/issues?page=2'))?.href).toBe('http://acme.localhost:5173/-/projects/WEB/issues?page=2');
    expect(rewriteInput(at('/for-you'))?.pathname).toBe(`/${HOST_ORGANIZATION}/for-you`);
    expect(rewriteInput(at('/admin/members'))?.pathname).toBe('/-/admin/members');
  });

  it('leaves slugs, top-level pages and the root alone', () => {
    expect(rewriteInput(at('/acme/projects/WEB'))).toBeUndefined();
    expect(rewriteInput(at('/session'))).toBeUndefined();
    expect(rewriteInput(at('/system/admin/members'))).toBeUndefined();
    expect(rewriteInput(at('/'))).toBeUndefined();
  });

  it('takes the placeholder out of the address', () => {
    expect(rewriteOutput(at('/-/projects/WEB/issues?page=2'))?.href).toBe('http://acme.localhost:5173/projects/WEB/issues?page=2');
    expect(rewriteOutput(at('/-'))?.pathname).toBe('/for-you');
  });

  it("drops the host organization's own slug once known, and only that one", () => {
    expect(rewriteOutput(at('/acme/projects/WEB'))).toBeUndefined();

    setHostSlug('acme');

    expect(getHostSlug()).toBe('acme');
    expect(rewriteOutput(at('/acme/projects/WEB'))?.pathname).toBe('/projects/WEB');
    expect(rewriteOutput(at('/acme-west/projects/WEB'))).toBeUndefined();
  });

  it("names the host's organization by its slug in a route path, once known", () => {
    expect(canonicalPathname('/-/projects/WEB/issues')).toBe('/-/projects/WEB/issues');

    setHostSlug('acme');

    expect(canonicalPathname('/-/projects/WEB/issues')).toBe('/acme/projects/WEB/issues');
    expect(canonicalPathname('/-')).toBe('/acme');
    expect(canonicalPathname('/acme-west/projects/WEB')).toBe('/acme-west/projects/WEB');
    expect(canonicalPathname('/system/admin/members')).toBe('/system/admin/members');
  });

  it('round-trips: what the address shows reads back as the same route', () => {
    const route = at('/-/projects/WEB/admin/access');
    const shown = rewriteOutput(route)!;
    expect(rewriteInput(shown)?.pathname).toBe(route.pathname);
  });
});

describe('scopeHref (GU-117)', () => {
  it('builds each kind of address', () => {
    expect(scopeHref(acme, [system], 'for-you')).toBe('/acme/for-you');
    expect(scopeHref(web, [acme, system], 'issues')).toBe('/acme/projects/WEB/issues');
    expect(scopeHref(web, [acme, system], '/admin/members')).toBe('/acme/projects/WEB/admin/members');
    expect(scopeHref(system, [], 'admin/members')).toBe('/system/admin/members');
    expect(scopeHref(acme, [system])).toBe('/acme');
  });

  it('a project in a child organization uses the nearest organization', () => {
    const west = { levelKey: 'tenant', key: 'acme-west' };
    expect(scopeHref(web, [west, acme, system], 'issues')).toBe('/acme-west/projects/WEB/issues');
  });

  it('null without the keys it needs', () => {
    expect(scopeHref({ levelKey: 'tenant', key: null }, [system])).toBeNull();
    expect(scopeHref(web, [{ levelKey: 'tenant', key: null }, system])).toBeNull();
    expect(scopeHref({ levelKey: 'team', key: 'T1' }, [acme, system])).toBeNull();
  });
});

describe('withSegment', () => {
  it('replaces one segment, keeping the rest and the query', () => {
    expect(withSegment('/acme/projects/web/issues?page=2', 3, 'WEB')).toBe('/acme/projects/WEB/issues?page=2');
    expect(withSegment('/ACME/for-you', 1, 'acme')).toBe('/acme/for-you');
    // GU-113: an address with a project's old key becomes the current key's, keeping the page and query
    expect(withSegment('/acme/projects/OLD/admin/members?page=2', 3, 'SHOP')).toBe('/acme/projects/SHOP/admin/members?page=2');
  });
});
