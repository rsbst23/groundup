import { describe, expect, it } from 'vitest';
import { GENERIC_OUTCOME_MESSAGE, KNOWN_OUTCOME_CODES, offersSignOut, outcomeMessage } from './outcomeMessages';

describe('outcomeMessage', () => {
  it.each([
    'REAUTH_REQUIRED',
    'CSRF_STATE_MISMATCH',
    'FLOW_ALREADY_CONSUMED',
    'FLOW_EXPIRED',
    'IDP_ERROR',
    'ACCESS_DENIED',
    'NO_DEFAULT_TENANT',
    'EMAIL_NOT_VERIFIED',
    'INVITATION_EMAIL_MISMATCH',
    'INVITATION_REQUIRED',
    'ACCESS_REMOVED',
    'WRONG_REALM',
  ])('%s has its own explanation', (code) => {
    expect(KNOWN_OUTCOME_CODES).toContain(code);
    expect(outcomeMessage(code)).not.toBe(GENERIC_OUTCOME_MESSAGE);
  });

  it('gives the generic explanation for other codes', () => {
    expect(outcomeMessage('TOKEN_GENERATION_FAILED')).toBe(GENERIC_OUTCOME_MESSAGE);
  });
});

describe('offersSignOut (GU-69 part 2)', () => {
  it('offers to sign out of the company sign-in after an enterprise refusal', () => {
    expect(offersSignOut('INVITATION_REQUIRED')).toBe(true);
    expect(offersSignOut('ACCESS_REMOVED')).toBe(true);
  });

  it('offers Sign in again for the others', () => {
    expect(offersSignOut('REAUTH_REQUIRED')).toBe(false);
    expect(offersSignOut('WRONG_REALM')).toBe(false);
  });
});
