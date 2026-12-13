import type { MouseEvent } from 'react';
import { describe, expect, it, vi } from 'vitest';
import { handlePlainClick, samePageIn } from './scopeHref';

const from = 'tenant:0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b';
const to = 'workspace:0190a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5c';

describe('samePageIn', () => {
  it.each([
    [`/s/${from}/members`, `/s/${to}/members`],
    [`/s/${from}/roles`, `/s/${to}/roles`],
    [`/s/${from}/system-members`, `/s/${to}/system-members`],
  ])('keeps the page: %s', (pathname, expected) => {
    expect(samePageIn(pathname, to)).toBe(expected);
  });

  it.each([
    [`/s/${from}/roles/r1`, `/s/${to}/roles`],
    [`/s/${from}/policies/p1`, `/s/${to}/policies`],
    [`/s/${from}/members/u1/permissions`, `/s/${to}/members`],
    [`/s/${from}/settings/x/y`, `/s/${to}/settings`],
  ])('a detail page goes to its list (the id belongs to the old scope): %s', (pathname, expected) => {
    expect(samePageIn(pathname, to)).toBe(expected);
  });

  it.each([`/s/${from}/settings/demo.count`, `/s/${from}/settings/admin`])('a setting keeps its key (the same in every scope): %s', (pathname) => {
    expect(samePageIn(pathname, to)).toBe(pathname.replace(from, to));
  });

  it.each([`/s/${from}/`, `/s/${from}`, '/session', '/', `/s/${from}/unknown`])('otherwise the home page: %s', (pathname) => {
    expect(samePageIn(pathname, to)).toBe(`/s/${to}`);
  });
});

describe('handlePlainClick', () => {
  const click = (init: Partial<MouseEvent<HTMLElement>>) =>
    ({ button: 0, defaultPrevented: false, preventDefault: vi.fn(), ...init }) as unknown as MouseEvent<HTMLElement>;

  it('handles a plain left click', () => {
    const go = vi.fn();
    const event = click({});
    expect(handlePlainClick(event, go)).toBe(true);
    expect(go).toHaveBeenCalledOnce();
    expect(event.preventDefault).toHaveBeenCalled();
  });

  it.each([{ ctrlKey: true }, { metaKey: true }, { shiftKey: true }, { altKey: true }, { button: 1 }])(
    'leaves %o to the browser (a new tab or window)',
    (init) => {
      const go = vi.fn();
      expect(handlePlainClick(click(init), go)).toBe(false);
      expect(go).not.toHaveBeenCalled();
    },
  );
});
