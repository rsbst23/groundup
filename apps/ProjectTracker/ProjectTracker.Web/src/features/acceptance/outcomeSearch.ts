import type { z } from 'zod';
import { isCallbackLanding, sessionSearchSchema } from '../session/sessionSearch';

/**
 * The sign-in outcome the callback adds when it returns to an accept or join page (GU-87):
 * the Session page's rules (`result`, `alreadyMember`, `error`, `idpError`), without `next`.
 * Anything that does not match is dropped.
 */
export const acceptanceOutcomeSchema = sessionSearchSchema.omit({ next: true });

export type AcceptanceOutcome = z.infer<typeof acceptanceOutcomeSchema>;

/** True when the page was opened by the callback rather than from the link itself. */
export function hasOutcome(outcome: AcceptanceOutcome): boolean {
  return isCallbackLanding(outcome);
}

/** What an accept or join page is about. */
export type AcceptanceKind = 'invitation' | 'joinLink';

/** The page the callback returns to: the same accept or join page, so the token is still there. */
export function acceptanceReturnUrl(kind: AcceptanceKind, token: string): string {
  return `${kind === 'invitation' ? '/invite' : '/join'}/${encodeURIComponent(token)}`;
}

/**
 * Where an invitation link opened on the wrong address must go (GU-69 part 2): an enterprise organization's invitation
 * is accepted on that organization's own address, so on any other the page moves to the same invite page there. Null
 * when the page is already on it, or the invitation is not an enterprise one.
 */
export function organizationInviteUrl(organizationOrigin: string | null | undefined, currentOrigin: string, token: string): string | null {
  if (!organizationOrigin) {
    return null;
  }
  let target: string;
  try {
    target = new URL(organizationOrigin).origin;
  } catch {
    return null; // Not an address: stay, and let accept answer for the wrong organization
  }
  return target === new URL(currentOrigin).origin ? null : `${target}${acceptanceReturnUrl('invitation', token)}`;
}

const reasons: Record<string, string> = {
  not_found: 'This link is not valid. It may have been replaced by a newer one (ask for it again), or not copied completely.',
  revoked: 'This was withdrawn by the organization.',
  expired: 'This has expired. Ask the organization for a new one.',
  accepted: 'This invitation was already used.',
  used_up: 'This link has reached its maximum number of uses.',
};

/** Why a lookup says the link cannot be used, in plain words. */
export function lookupReasonText(reason: string | null): string {
  return (reason && reasons[reason]) ?? 'This link cannot be used.';
}
