import { describe, expect, it } from 'vitest';
import { anotherDialogOpen, isSearchShortcut, isSlashShortcut, type DialogRoot } from './searchShortcuts';

const keys = { ctrlKey: false, metaKey: false, altKey: false, shiftKey: false };
const slash = { key: '/', ctrlKey: false, metaKey: false, altKey: false, isComposing: false, keyCode: 191 };
const element = (tagName: string, editable = false) => ({ tagName, isContentEditable: editable }) as unknown as Element;

describe('Ctrl K (GU-169, Q8)', () => {
  it('is Ctrl K or Cmd K, in either case', () => {
    expect(isSearchShortcut({ ...keys, key: 'k', ctrlKey: true })).toBe(true);
    expect(isSearchShortcut({ ...keys, key: 'K', ctrlKey: true })).toBe(true);
    expect(isSearchShortcut({ ...keys, key: 'k', metaKey: true })).toBe(true);
  });

  it('is not K alone, with Alt or with Shift, or another key', () => {
    expect(isSearchShortcut({ ...keys, key: 'k' })).toBe(false);
    expect(isSearchShortcut({ ...keys, key: 'k', ctrlKey: true, altKey: true })).toBe(false);
    expect(isSearchShortcut({ ...keys, key: 'k', ctrlKey: true, shiftKey: true })).toBe(false);
    expect(isSearchShortcut({ ...keys, key: 'j', ctrlKey: true })).toBe(false);
  });
});

describe('the / key (GU-169, Q8)', () => {
  it('opens search on a page, with the focus on the body or a button', () => {
    expect(isSlashShortcut(slash, element('BODY'), false)).toBe(true);
    expect(isSlashShortcut(slash, element('BUTTON'), false)).toBe(true);
    expect(isSlashShortcut(slash, null, false)).toBe(true);
  });

  it.each(['INPUT', 'TEXTAREA', 'SELECT'])('is typed, not a shortcut, in a %s', (tag) => {
    expect(isSlashShortcut(slash, element(tag), false)).toBe(false);
  });

  it('is typed in editable content', () => {
    expect(isSlashShortcut(slash, element('DIV', true), false)).toBe(false);
  });

  it('is not a shortcut with Ctrl, Alt or Cmd held', () => {
    expect(isSlashShortcut({ ...slash, ctrlKey: true }, null, false)).toBe(false);
    expect(isSlashShortcut({ ...slash, altKey: true }, null, false)).toBe(false);
    expect(isSlashShortcut({ ...slash, metaKey: true }, null, false)).toBe(false);
  });

  it('is not a shortcut while text is being composed (an IME)', () => {
    expect(isSlashShortcut({ ...slash, isComposing: true }, null, false)).toBe(false);
    expect(isSlashShortcut({ ...slash, keyCode: 229 }, null, false)).toBe(false);
  });

  it('is not a shortcut while another dialog is open', () => {
    expect(isSlashShortcut(slash, null, true)).toBe(false);
  });

  it('is only the / key', () => {
    expect(isSlashShortcut({ ...slash, key: '?' }, null, false)).toBe(false);
  });
});

describe('another dialog open', () => {
  /** A fake document: each element says which others it contains. */
  const node = (name: string, contains: string[] = []) => ({ name, contains: (other: unknown) => contains.includes((other as { name: string }).name) });
  const root = (...nodes: ReturnType<typeof node>[]): DialogRoot => ({ querySelectorAll: () => nodes });

  it('is false with nothing open', () => {
    expect(anotherDialogOpen(root())).toBe(false);
  });

  it('is true for a dialog or menu when search is not open', () => {
    expect(anotherDialogOpen(root(node('create-dialog')))).toBe(true);
  });

  it("does not count search's own panel, the modal around it or what is inside it", () => {
    const panel = node('panel');
    const modal = node('modal', ['panel']);
    const inside = node('inside');
    const own = { ...panel, contains: (other: unknown) => (other as { name: string }).name === 'inside' };
    expect(anotherDialogOpen(root(modal, own, inside), own)).toBe(false);
  });

  it('counts another dialog even while search is open', () => {
    const own = node('panel');
    expect(anotherDialogOpen(root(node('modal', ['panel']), own, node('menu')), own)).toBe(true);
  });
});
