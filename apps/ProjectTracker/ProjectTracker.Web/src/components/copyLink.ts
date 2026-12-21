/** What a copy attempt did: copied, or (no clipboard access) the text was selected for a manual copy. */
export type CopyOutcome = 'copied' | 'selected';

/** The words under a link field after a copy attempt. */
export function copyOutcomeText(outcome: CopyOutcome | null): string | undefined {
  switch (outcome) {
    case 'copied':
      return 'Copied.';
    case 'selected':
      return 'The link is selected: press Ctrl+C (or Cmd+C) to copy it.';
    default:
      return undefined;
  }
}

/**
 * Copies `text` to the clipboard; without clipboard access (not a secure context, or refused) runs `select` so the
 * person can copy it themselves.
 */
export async function copyOrSelect(text: string, select: () => void): Promise<CopyOutcome> {
  try {
    await navigator.clipboard.writeText(text);
    return 'copied';
  } catch {
    select();
    return 'selected';
  }
}
