import type { ClientKeyDto, ClientKeysOverviewDto } from '../../api/clientKeys';
import { ClientKeyOrigin, ClientKeyPurpose, ClientKeyStatus } from '../../api/labels';

/** The overview's query key; the dialogs refresh it after a change. */
export const CLIENT_KEYS_QUERY_KEY = ['system', 'client-keys'] as const;

/** The page's action that is the way back when the keys and Keycloak are out of step, and that replaces the provisioning key. */
export const REPAIR = 'Repair with Keycloak admin';

/** A date from the API as YYYY-MM-DD (the day is what matters for a key's due date). */
export function dayOf(iso: string): string {
  return iso.slice(0, 10);
}

/** The chip colour of a key's status. */
export function statusColor(status: number): 'default' | 'info' | 'success' | 'warning' {
  switch (status) {
    case ClientKeyStatus.New:
      return 'info';
    case ClientKeyStatus.Active:
      return 'success';
    case ClientKeyStatus.Retiring:
      return 'warning';
    default:
      return 'default';
  }
}

/** Keys still published (New, Active, Retiring) first, then Retired; newest first within each, as the API sends them. */
export function inUseFirst(keys: readonly ClientKeyDto[]): ClientKeyDto[] {
  const retired = (key: ClientKeyDto) => key.status === ClientKeyStatus.Retired;
  return [...keys.filter((k) => !retired(k)), ...keys.filter(retired)];
}

/** What a key is doing now and what, if anything, someone has to do about it. */
export function keyNote(key: ClientKeyDto): string {
  const due = dayOf(key.rotationDueAt);
  const provisioning = key.purpose === ClientKeyPurpose.Provisioning;
  switch (key.status) {
    case ClientKeyStatus.New:
      return 'Being published to every client; it starts signing once all of them have it.';
    case ClientKeyStatus.Active:
      if (provisioning) {
        return key.needsReplacement
          ? `Due ${due}: use ${REPAIR} and give the provisioning client a new key.`
          : `Replaced with ${REPAIR}; due ${due}.`;
      }
      if (key.origin === ClientKeyOrigin.Imported) {
        return key.needsReplacement
          ? `Due ${due}: import its replacement, or Rotate now to go back to a generated key.`
          : `Imported: not rotated automatically. Due ${due}.`;
      }
      return `Rotates automatically on ${due}.`;
    case ClientKeyStatus.Retiring:
      if (provisioning && key.privateKeyErased) {
        return `No longer signs; still on the provisioning client until the next ${REPAIR}.`;
      }
      return 'No longer signs; still published for sign-ins in flight, then removed.';
    case ClientKeyStatus.Retired:
      return 'Removed from every client.';
    default:
      return '';
  }
}

/** The last check of the clients, in words; `warning` when some did not carry the keys. */
export function clientCheck(overview: ClientKeysOverviewDto, formatTime: (iso: string) => string): { text: string; warning: boolean } {
  if (!overview.lastVerifiedAt) {
    return { text: 'The clients have not been checked yet; the background run checks them once a day.', warning: false };
  }

  const when = formatTime(overview.lastVerifiedAt);
  const behind = overview.targetsBehind ?? 0;
  if (behind === 0) {
    return { text: `Every client carried the current keys at the last check (${when}).`, warning: false };
  }

  const clients = behind === 1 ? '1 client' : `${behind} clients`;
  return {
    text: `${clients} did not carry the current keys at the last check (${when}). If this stays, use ${REPAIR}.`,
    warning: true,
  };
}

/** The keys a person has to replace soon (or already should have). */
export function keysNeedingReplacement(overview: ClientKeysOverviewDto): ClientKeyDto[] {
  return overview.keys.filter((key) => key.needsReplacement);
}

/** `buffer` as a PEM block with `label`, 64 characters a line. */
export function toPem(label: string, buffer: ArrayBuffer): string {
  let binary = '';
  for (const byte of new Uint8Array(buffer)) {
    binary += String.fromCharCode(byte);
  }
  const lines = btoa(binary).match(/.{1,64}/g) ?? [];
  return [`-----BEGIN ${label}-----`, ...lines, `-----END ${label}-----`].join('\n');
}

/**
 * A new P-256 private key as PEM PKCS#8, made in the browser (development only: it lets the walkthrough import a key
 * without openssl). The key exists only in this page and the request that imports it.
 */
export async function newTestKeyPem(): Promise<string> {
  const pair = await crypto.subtle.generateKey({ name: 'ECDSA', namedCurve: 'P-256' }, true, ['sign', 'verify']);
  return toPem('PRIVATE KEY', await crypto.subtle.exportKey('pkcs8', pair.privateKey));
}

/** Whether pasted text looks like one PEM block, so the import can be sent (the API checks the rest and says why). */
export function looksLikePem(text: string): boolean {
  const trimmed = text.trim();
  return /^-----BEGIN [A-Z ]+-----[\s\S]+-----END [A-Z ]+-----$/.test(trimmed);
}
