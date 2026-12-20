import { describe, expect, it } from 'vitest';
import { InvitationStatus } from '../../api/labels';
import { firstAdminActions, registrationText } from './firstAdmin';

describe('first-admin invitation actions (GU-69)', () => {
  it('resends and revokes a pending or expired invitation, and does not invite another', () => {
    for (const status of [InvitationStatus.Pending, InvitationStatus.Expired]) {
      expect(firstAdminActions(status)).toEqual({ resend: true, revoke: true, invite: false, accepted: false });
    }
  });

  it('invites again after a revoke, or when there was never an invitation', () => {
    for (const status of [InvitationStatus.Revoked, null]) {
      expect(firstAdminActions(status)).toEqual({ resend: false, revoke: false, invite: true, accepted: false });
    }
  });

  it('offers nothing once the first admin has joined', () => {
    expect(firstAdminActions(InvitationStatus.Accepted)).toEqual({ resend: false, revoke: false, invite: false, accepted: true });
  });
});

describe('the realm after the first admin joined (GU-69 part 2)', () => {
  const format = (iso: string) => `on ${iso.slice(0, 10)}`;

  it('says when registration closed', () => {
    expect(registrationText('2026-12-21T10:00:00Z', format)).toBe("Registration in the organization's realm closed on 2026-12-21.");
  });

  it('says it closes soon while the API has not closed it yet', () => {
    expect(registrationText(null, format)).toBe("Registration in the organization's realm closes within a few minutes.");
  });
});
