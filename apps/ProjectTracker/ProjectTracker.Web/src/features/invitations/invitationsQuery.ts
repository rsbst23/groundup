import type { ListState } from '../list/listSearch';
import { keepPreviousData, queryOptions, useMutation, useQueryClient } from '@tanstack/react-query';
import { createInvitations, listInvitations, resendInvitation, revokeInvitation } from '../../api/invitations';
import { InvitationStatus } from '../../api/labels';
import type { InvitationBatchOutcome, InvitationDto } from '../../api/types';
import { membersKey } from '../members/membersQuery';

/** Every invitations query key starts with this; the tenant is part of the key. */
export const invitationsKey = ['invitations'] as const;

/** One view (page, sort, search, status) of the current tenant's invitations; each view is cached separately. */
export function invitationsQueryOptions(tenantId: string, state: ListState) {
  return queryOptions({
    queryKey: [...invitationsKey, tenantId, state] as const,
    queryFn: ({ signal }) => listInvitations(state, signal),
    placeholderData: keepPreviousData,
  });
}

/** Resend and revoke apply to invitations not used or withdrawn yet. */
export function canResendOrRevoke(invitation: InvitationDto): boolean {
  return invitation.status === InvitationStatus.Pending || invitation.status === InvitationStatus.Expired;
}

/** A plain email check before calling the API (which validates it too). */
export function looksLikeEmail(value: string): boolean {
  return /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value.trim());
}

/**
 * The emails typed into the invite form: one per line or separated by commas or semicolons, trimmed, blanks dropped,
 * and each address once (ignoring case), in the order typed. `invalid` holds those that are not email addresses.
 */
export function parseEmails(text: string): { emails: string[]; invalid: string[] } {
  const seen = new Set<string>();
  const emails: string[] = [];
  for (const part of text.split(/[\n,;]/)) {
    const email = part.trim();
    if (email !== '' && !seen.has(email.toLowerCase())) {
      seen.add(email.toLowerCase());
      emails.push(email);
    }
  }
  return { emails, invalid: emails.filter((email) => !looksLikeEmail(email)) };
}

/** How each bulk result reads in the result table. */
export const invitationOutcomeLabel: Record<InvitationBatchOutcome, string> = {
  created: 'Invited',
  alreadyMember: 'Already a member',
  alreadyInvited: 'Already invited',
  invalid: 'Not an email address',
  refused: 'Not invited',
};

/**
 * The invitation actions. Each reloads the invitations, and the members too: an invitation adds
 * a pending member, and revoking it removes that member.
 */
export function useInvitationActions() {
  const queryClient = useQueryClient();
  const reload = async () => {
    await queryClient.invalidateQueries({ queryKey: invitationsKey });
    await queryClient.invalidateQueries({ queryKey: membersKey });
  };

  return {
    create: useMutation({ mutationFn: createInvitations, onSuccess: reload }),
    resend: useMutation({ mutationFn: (invitation: InvitationDto) => resendInvitation(invitation.id), onSuccess: reload }),
    revoke: useMutation({ mutationFn: (invitation: InvitationDto) => revokeInvitation(invitation.id), onSuccess: reload }),
  };
}
