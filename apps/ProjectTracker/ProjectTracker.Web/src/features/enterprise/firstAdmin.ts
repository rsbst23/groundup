import { InvitationStatus, invitationStatusLabel } from '../../api/labels';
import type { InvitationDto } from '../../api/types';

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
/**
 * What the dialog says about the realm once the first admin has joined (GU-69 part 2). Registration closes as they
 * join; if Keycloak could not be reached then, the API closes it within minutes.
 */
export function registrationText(registrationClosedAt: string | null, format: (iso: string) => string): string {
  return registrationClosedAt
    ? `Registration in the organization's realm closed ${format(registrationClosedAt)}.`
    : "Registration in the organization's realm closes within a few minutes.";
}

/**
 * What the Session page says about an organization its creator made (GU-69 part 3), and whether it offers First
 * admin: the creator manages the first admin's invitation until a first admin has joined, then the organization's own
 * admins take over.
 */
export function createdOrganizationSummary(invitation: Pick<InvitationDto, 'email' | 'status'> | null): {
  text: string;
  canManageFirstAdmin: boolean;
} {
  if (!invitation) {
    return { text: 'No first admin is invited yet.', canManageFirstAdmin: true };
  }
  if (invitation.status === InvitationStatus.Accepted) {
    return { text: `Its first admin, ${invitation.email}, has joined. Its admins invite everyone else.`, canManageFirstAdmin: false };
  }
  return { text: `First admin ${invitation.email}: ${invitationStatusLabel(invitation.status)}.`, canManageFirstAdmin: true };
}

export function firstAdminActions(status: number | null): FirstAdminActions {
  const open = status === InvitationStatus.Pending || status === InvitationStatus.Expired;
  return {
    resend: open,
    revoke: open,
    invite: status === null || status === InvitationStatus.Revoked,
    accepted: status === InvitationStatus.Accepted,
  };
}
