import { describe, expect, it } from 'vitest';
import { isCollapsed, isToggleShortcut, isTypingTarget, readStoredChoice } from './useSidebarState';

describe('the sidebar choice', () => {
  it.each([
    ['expanded', 'expanded'],
    ['collapsed', 'collapsed'],
    [null, null],
    ['', null],
    ['open', null],
    ['COLLAPSED', null],
  ] as const)('readStoredChoice_%s_Is%s', (value, choice) => {
    expect(readStoredChoice(value)).toBe(choice);
  });

  it.each([
    [null, 'wide', false],
    [null, 'narrow', true],
    ['collapsed', 'wide', true],
    ['expanded', 'narrow', false],
    ['collapsed', 'narrow', true],
    ['expanded', 'wide', false],
  ] as const)('isCollapsed_Stored%s_%s_Is%s', (stored, mode, collapsed) => {
    expect(isCollapsed(stored, mode)).toBe(collapsed);
  });
});

describe('Ctrl [', () => {
  const key = (k: string, mods: Partial<Record<'ctrlKey' | 'metaKey' | 'altKey' | 'shiftKey', boolean>> = {}) => ({
    key: k,
    ctrlKey: false,
    metaKey: false,
    altKey: false,
    shiftKey: false,
    ...mods,
  });

  it.each([
    [key('[', { ctrlKey: true }), true],
    [key('[', { metaKey: true }), true],
    [key('['), false],
    [key(']', { ctrlKey: true }), false],
    [key('[', { ctrlKey: true, shiftKey: true }), false],
    [key('[', { ctrlKey: true, altKey: true }), false],
  ])('isToggleShortcut_%#', (event, expected) => {
    expect(isToggleShortcut(event)).toBe(expected);
  });

  it.each([
    ['INPUT', false, true],
    ['TEXTAREA', false, true],
    ['SELECT', false, true],
    ['DIV', true, true],
    ['DIV', false, false],
    ['BUTTON', false, false],
  ])('isTypingTarget_%s_Editable%s_Is%s', (tagName, isContentEditable, expected) => {
    expect(isTypingTarget({ tagName, isContentEditable } as unknown as Element)).toBe(expected);
  });

  it('isTypingTarget_Nothing_IsFalse', () => {
    expect(isTypingTarget(null)).toBe(false);
  });
});
