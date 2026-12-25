import { describe, expect, it } from 'vitest';
import { signInSearchSchema, signInState } from './signInState';

const parse = (search: Record<string, unknown>) => signInSearchSchema.parse(search);

describe('signInSearchSchema', () => {
  it('reads go and signedOut as booleans or strings', () => {
    expect(parse({ go: true, system: 'true', signedOut: 'true' })).toMatchObject({ go: true, system: true, signedOut: true });
  });

  it('drops anything else', () => {
    const search = parse({ go: 'yes', signedOut: false, next: '//evil.example.com', error: '<b>' });
    expect(search.go).toBeUndefined();
    expect(search.signedOut).toBeUndefined();
    expect(search.next).toBeUndefined();
    expect(search.error).toBeUndefined();
  });

  it('keeps the sign-in outcome and next', () => {
    expect(parse({ result: 'signed_in', next: '/acme/for-you' })).toMatchObject({ result: 'signed_in', next: '/acme/for-you' });
  });
});

describe('signInState', () => {
  it('handles a sign-in outcome first, signed in or not', () => {
    expect(signInState(parse({ result: 'signed_in', go: true }), true)).toBe('outcome');
    expect(signInState(parse({ error: 'FLOW_EXPIRED', go: true }), false)).toBe('outcome');
  });

  it('never starts a sign-in after an error', () => {
    expect(signInState(parse({ error: 'ACCESS_REMOVED', go: true }), false)).not.toBe('go');
  });

  it('starts the sign-in at once with go when signed out', () => {
    expect(signInState(parse({ go: true, next: '/acme/projects' }), false)).toBe('go');
  });

  it('goes home when signed in with nothing to handle', () => {
    expect(signInState(parse({ go: true }), true)).toBe('home');
    expect(signInState(parse({}), true)).toBe('home');
  });

  it('says signed out after a sign-out or when opened by its address', () => {
    expect(signInState(parse({ signedOut: true }), false)).toBe('signedOut');
    expect(signInState(parse({}), false)).toBe('signedOut');
    expect(signInState(parse({ go: true, signedOut: true }), false)).toBe('signedOut');
  });
});
