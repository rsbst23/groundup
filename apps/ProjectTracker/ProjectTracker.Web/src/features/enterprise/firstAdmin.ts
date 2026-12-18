import { InvitationStatus } from '../../api/labels';

/** What the first-admin dialog offers for the latest invitation's status (null: there is none). */
export interface FirstAdminActions {
  resend: boolean;
  revoke: boolean;
  invite: boolean;
  accepted: boolean;
}

/**
 * The API resends and revokes a pending or expired invitation, and invites again only when none is pending
 * (after a revoke, or when there was never one). An accepted invitation means the organization has its admin.
 */
export function firstAdminActions(status: number | null): FirstAdminActions {
  const open = status === InvitationStatus.Pending || status === InvitationStatus.Expired;
  return {
    resend: open,
    revoke: open,
    invite: status === null || status === InvitationStatus.Revoked,
    accepted: status === InvitationStatus.Accepted,
  };
}
