import { identityColors } from '../../theme/tokens';

/**
 * An avatar's color for a scope or a person (GU-165): chosen by the id, so it stays the same across renames and on
 * every page. A simple string hash (FNV-1a) into `identityColors`.
 */
export function identityColor(id: string): string {
  let hash = 0x811c9dc5;
  for (let i = 0; i < id.length; i++) {
    hash ^= id.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193);
  }
  return identityColors[(hash >>> 0) % identityColors.length]!;
}

/** An organization's or project's letter: the first letter or digit of its name, upper case; `?` for none. */
export function scopeInitial(name: string | null | undefined): string {
  const letter = name?.match(/[\p{L}\p{N}]/u)?.[0];
  return letter ? letter.toLocaleUpperCase() : '?';
}

/**
 * A person's initials: the first letters of the first two words of the display name, else of the email's local part
 * (split at dots, dashes, underscores and plus signs); one letter when there is one word.
 */
export function personInitials(displayName: string | null | undefined, email: string | null | undefined): string {
  const fromName = (displayName ?? '').trim();
  const source = fromName !== '' ? fromName : (email ?? '').split('@')[0]!;
  const words = source.split(fromName !== '' ? /\s+/ : /[.\-_+\s]+/).filter((word) => /[\p{L}\p{N}]/u.test(word));
  const letters = words.slice(0, 2).map((word) => scopeInitial(word));
  return letters.length > 0 ? letters.join('') : '?';
}
