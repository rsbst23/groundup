import { afterEach, describe, expect, it, vi } from 'vitest';
import { copyOrSelect, copyOutcomeText } from './copyLink';

describe('copyOrSelect', () => {
  afterEach(() => {
    vi.unstubAllGlobals();
  });

  it('copies the link when the clipboard is available, without selecting it', async () => {
    const writeText = vi.fn().mockResolvedValue(undefined);
    vi.stubGlobal('navigator', { clipboard: { writeText } });
    const select = vi.fn();

    await expect(copyOrSelect('http://acme.localhost:5173/invite/t', select)).resolves.toBe('copied');

    expect(writeText).toHaveBeenCalledWith('http://acme.localhost:5173/invite/t');
    expect(select).not.toHaveBeenCalled();
  });

  it('selects the text for a manual copy when the clipboard refuses', async () => {
    vi.stubGlobal('navigator', { clipboard: { writeText: vi.fn().mockRejectedValue(new Error('denied')) } });
    const select = vi.fn();

    await expect(copyOrSelect('http://localhost:5173/invite/t', select)).resolves.toBe('selected');

    expect(select).toHaveBeenCalledOnce();
  });

  it('selects the text when there is no clipboard at all (not a secure context)', async () => {
    vi.stubGlobal('navigator', {});
    const select = vi.fn();

    await expect(copyOrSelect('http://localhost:5173/invite/t', select)).resolves.toBe('selected');

    expect(select).toHaveBeenCalledOnce();
  });
});

describe('copyOutcomeText', () => {
  it('says what happened, and nothing before a copy', () => {
    expect(copyOutcomeText('copied')).toBe('Copied.');
    expect(copyOutcomeText('selected')).toMatch(/Ctrl\+C/);
    expect(copyOutcomeText(null)).toBeUndefined();
  });
});
