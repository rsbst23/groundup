import { describe, expect, it } from 'vitest';
import { acceptanceOutcomeSchema, acceptanceReturnUrl, hasOutcome, lookupReasonText, organizationInviteUrl } from './outcomeSearch';

describe('acceptanceOutcomeSchema', () => {
  it('keeps the callback values', () => {
    expect(acceptanceOutcomeSchema.parse({ result: 'signed_in', alreadyMember: 'true' })).toEqual({
      result: 'signed_in',
      alreadyMember: true,
    });
    expect(acceptanceOutcomeSchema.parse({ error: 'INVITATION_EMAIL_MISMATCH', idpError: 'access_denied' })).toEqual({
      error: 'INVITATION_EMAIL_MISMATCH',
      idpError: 'access_denied',
    });
  });

  it('drops crafted values and has no next', () => {
    const parsed = acceptanceOutcomeSchema.parse({
      result: 'owned',
      error: '<script>',
      idpError: 'Bad Value',
      alreadyMember: 'yes',
      next: '/members',
    });
    expect(parsed).toEqual({});
    expect(hasOutcome(parsed)).toBe(false);
  });
});

describe('hasOutcome', () => {
  it('is true for a result or an error', () => {
    expect(hasOutcome({ result: 'no_tenant' })).toBe(true);
    expect(hasOutcome({ error: 'FLOW_EXPIRED' })).toBe(true);
    expect(hasOutcome({})).toBe(false);
  });
});

describe('acceptanceReturnUrl', () => {
  it('returns to the same page, with the token encoded', () => {
    expect(acceptanceReturnUrl('invitation', 'abc')).toBe('/invite/abc');
    expect(acceptanceReturnUrl('joinLink', 'a/b+c')).toBe('/join/a%2Fb%2Bc');
  });
});

describe('lookupReasonText', () => {
  it('explains each reason, and anything else generically', () => {
    for (const reason of ['not_found', 'revoked', 'expired', 'accepted', 'used_up']) {
      expect(lookupReasonText(reason)).not.toBe('This link cannot be used.');
    }
    expect(lookupReasonText('something_new')).toBe('This link cannot be used.');
    expect(lookupReasonText(null)).toBe('This link cannot be used.');
  });
});

describe('organizationInviteUrl', () => {
  it("moves an enterprise invitation to the same page on the organization's address", () => {
    expect(organizationInviteUrl('https://acme.example.com', 'https://example.com', 'a/b')).toBe('https://acme.example.com/invite/a%2Fb');
    expect(organizationInviteUrl('http://acme.localhost:5173/', 'http://localhost:5173', 't')).toBe('http://acme.localhost:5173/invite/t');
  });

  it('stays when already there, for other invitations, and for an origin that is not an address', () => {
    expect(organizationInviteUrl('https://acme.example.com', 'https://acme.example.com', 't')).toBeNull();
    expect(organizationInviteUrl(null, 'https://example.com', 't')).toBeNull();
    expect(organizationInviteUrl(undefined, 'https://example.com', 't')).toBeNull();
    expect(organizationInviteUrl('not an address', 'https://example.com', 't')).toBeNull();
  });
});