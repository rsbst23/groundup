import { describe, expect, it } from 'vitest';
import { buildReturnUrl, isAppPath, MAX_NEXT_LENGTH, pageToReturnTo, signInHref } from './returnTo';

describe('isAppPath', () => {
  it.each(['/', '/members', '/data?page=2', '/invite/abc?org=acme'])('accepts %s', (value) => {
    expect(isAppPath(value)).toBe(true);
  });

  it.each([
    '',
    '//evil.example.com',
    '/\\evil.example.com',
    '/a\\b',
    'https://evil.example.com',
    'members',
    '/api/members',
    '/auth/callback',
    '/authors',
    '/swagger',
    '/setup',
    '/health',
  ])('refuses %s', (value) => {
    expect(isAppPath(value)).toBe(false);
  });

  it('refuses a value longer than the limit', () => {
    expect(isAppPath('/' + 'a'.repeat(MAX_NEXT_LENGTH))).toBe(false);
    expect(isAppPath('/' + 'a'.repeat(MAX_NEXT_LENGTH - 1))).toBe(true);
  });
});

describe('pageToReturnTo', () => {
  it('keeps the path and query', () => {
    expect(pageToReturnTo({ pathname: '/data', search: '?page=2&sort=name' })).toBe('/data?page=2&sort=name');
  });

  it('removes the callback values', () => {
    expect(pageToReturnTo({ pathname: '/members', search: '?result=signed_in&error=X&next=%2Fa&tab=2' })).toBe(
      '/members?tab=2',
    );
  });

  it('keeps the Session page like any other page', () => {
    expect(pageToReturnTo({ pathname: '/session', search: '?result=signed_in' })).toBe('/session');
  });

  it("is the sign-in page's next on the sign-in page", () => {
    expect(pageToReturnTo({ pathname: '/sign-in', search: '?next=%2Facme%2Fprojects&go=true' })).toBe('/acme/projects');
  });

  it('is null on the sign-in page without a good next', () => {
    expect(pageToReturnTo({ pathname: '/sign-in', search: '?signedOut=true' })).toBeNull();
    expect(pageToReturnTo({ pathname: '/sign-in', search: '?next=%2F%2Fevil.example.com' })).toBeNull();
    expect(pageToReturnTo({ pathname: '/sign-in', search: '?next=%2Fsign-in%3Fgo%3Dtrue' })).toBeNull();
  });
});

describe('buildReturnUrl', () => {
  it('is the sign-in page when starting there with nowhere to go', () => {
    expect(buildReturnUrl({ pathname: '/sign-in', search: '' })).toBe('/sign-in');
  });

  it("keeps the sign-in page's next", () => {
    expect(buildReturnUrl({ pathname: '/sign-in', search: '?next=%2Facme&go=true' })).toBe('/sign-in?next=%2Facme');
  });

  it('carries the starting page as next', () => {
    expect(buildReturnUrl({ pathname: '/data', search: '?page=2' })).toBe('/sign-in?next=%2Fdata%3Fpage%3D2');
    expect(buildReturnUrl({ pathname: '/', search: '' })).toBe('/sign-in?next=%2F');
  });

  it('drops next when the return URL would be too long for the API', () => {
    // 900 characters that each encode to three
    const page = '/' + '%'.repeat(900);
    expect(buildReturnUrl({ pathname: page, search: '' })).toBe('/sign-in');
  });

  it('gives a value the API accepts as a return URL (a single leading slash, no backslash or fragment)', () => {
    const value = buildReturnUrl({ pathname: '/invite/abc', search: '?org=acme#x' });
    expect(value.startsWith('/sign-in?next=')).toBe(true);
    expect(value).not.toMatch(/[\\#]/);
  });
});

describe('signInHref', () => {
  it('starts the sign-in at once and comes back to the page', () => {
    expect(signInHref('/acme/projects?tab=2')).toBe('/sign-in?next=%2Facme%2Fprojects%3Ftab%3D2&go=true');
  });

  it("asks for a System Admin's sign-in for System's pages", () => {
    expect(signInHref('/system/admin/members', true)).toBe('/sign-in?next=%2Fsystem%2Fadmin%2Fmembers&go=true&system=true');
  });

  it('leaves out a next that is not an app page', () => {
    expect(signInHref('//evil.example.com')).toBe('/sign-in?go=true');
    expect(signInHref('/sign-in?go=true')).toBe('/sign-in?go=true');
  });
});
