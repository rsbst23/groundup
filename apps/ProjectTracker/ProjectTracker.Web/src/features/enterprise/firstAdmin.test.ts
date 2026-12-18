import { describe, expect, it } from 'vitest';
import { InvitationStatus } from '../../api/labels';
import { firstAdminActions } from './firstAdmin';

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
