import { Users } from 'lucide-react';
import { describe, expect, it } from 'vitest';
import type { ResolvedScopeDto } from '../../api/types';
import {
  allProjectsHref,
  buildGroups,
  fallbackHref,
  flatRows,
  matchParts,
  moveHighlight,
  projectIssuesHref,
  type BuildInput,
  type IssueRowInput,
  type ProjectRowInput,
  type RecentRowInput,
} from './searchModel';
import type { SearchPage } from './searchPages';

const system = { levelKey: 'system', scopeId: 's', name: 'System', key: null };
const acmeScope = { levelKey: 'tenant', scopeId: 'a', name: 'Acme', key: 'acme' };
const organization: ResolvedScopeDto = { scope: acmeScope, chain: [system] };
const project: ResolvedScopeDto = { scope: { levelKey: 'project', scopeId: 'w', name: 'Website', key: 'WEB' }, chain: [acmeScope, system] };

const page = (label: string, area = 'Organization settings'): SearchPage => ({ href: `/acme/admin/${label.toLowerCase()}`, label, area, icon: Users });
const proj = (key: string): ProjectRowInput => ({ id: `id-${key}`, key, name: `Project ${key}`, href: `/acme/projects/${key}/issues` });
const issue = (n: number): IssueRowInput => ({ key: `WEB-${n}`, title: `Issue ${n}`, projectName: 'Website', href: `/acme/browse/WEB-${n}` });
const range = <T,>(count: number, make: (n: number) => T): T[] => Array.from({ length: count }, (_, i) => make(i + 1));
const recentProj = (key: string, viewedAt: number): RecentRowInput => ({ kind: 'project', ...proj(key), viewedAt });
const recentIssue = (n: number, viewedAt: number): RecentRowInput => ({ kind: 'issue', ...issue(n), viewedAt });

const empty: BuildInput = { text: '', recent: [], pages: [], projects: null, issues: null, allIssuesHref: '/acme/search?q=x', allProjectsHref: '/acme/projects?q=x' };
const titles = (input: BuildInput) => buildGroups(input).map((g) => g.title);

describe('groups before typing (Requirement 2)', () => {
  it('are Recent (projects) and Pages', () => {
    const groups = buildGroups({ ...empty, recent: [recentProj('A', 2), recentProj('B', 1)], pages: [page('For you', 'Your work')] });
    expect(groups.map((g) => [g.title, g.rows.map((r) => r.kind)])).toEqual([
      ['Recent', ['project', 'project']],
      ['Pages', ['page']],
    ]);
  });

  it('are only Pages with nothing recent', () => {
    expect(titles({ ...empty, pages: [page('For you')] })).toEqual(['Pages']);
  });

  it('show up to 5 recent ones, and never a View all row', () => {
    const groups = buildGroups({ ...empty, recent: range(7, (n) => recentProj(`P${n}`, n)) });
    expect(groups[0]!.rows).toHaveLength(5);
    expect(flatRows(groups).some((r) => r.kind.startsWith('all-'))).toBe(false);
  });

  it('mix recent projects and issues, newest first (GU-122)', () => {
    const groups = buildGroups({ ...empty, recent: [recentProj('A', 10), recentIssue(1, 30), recentProj('B', 20), recentIssue(2, 5)] });
    expect(groups[0]!.rows.map((r) => (r.kind === 'issue' ? r.key : r.kind === 'project' ? r.key : r.kind))).toEqual(['WEB-1', 'B', 'A', 'WEB-2']);
    expect(groups[0]!.rows[0]).toMatchObject({ kind: 'issue', title: 'Issue 1', projectName: 'Website', href: '/acme/browse/WEB-1' });
  });

  it('keep the newest 5 of both kinds', () => {
    const recent = [...range(4, (n) => recentProj(`P${n}`, n)), ...range(4, (n) => recentIssue(n, n + 10))];
    expect(buildGroups({ ...empty, recent })[0]!.rows.map((r) => r.kind)).toEqual(['issue', 'issue', 'issue', 'issue', 'project']);
  });

  it('are empty with nothing to show', () => {
    expect(buildGroups(empty)).toEqual([]);
  });
});

describe('groups after typing (Requirement 3)', () => {
  it('are Issues, Projects, Pages in that order, without an empty one', () => {
    const input = { ...empty, text: 'web', issues: { items: [issue(1)], total: 1 }, projects: { items: [proj('WEB')], total: 1 }, pages: [page('Members')] };
    expect(titles(input)).toEqual(['Issues', 'Projects', 'Pages']);
    expect(titles({ ...input, issues: { items: [], total: 0 } })).toEqual(['Projects', 'Pages']);
    expect(titles({ ...input, projects: { items: [], total: 0 }, pages: [] })).toEqual(['Issues']);
  });

  it('leave out a group that is not asked (null)', () => {
    expect(titles({ ...empty, text: 'web', projects: { items: [proj('WEB')], total: 1 } })).toEqual(['Projects']);
  });

  it('show an issue with its key, title and project', () => {
    const row = buildGroups({ ...empty, text: 'x', issues: { items: [issue(12)], total: 1 } })[0]!.rows[0]!;
    expect(row).toMatchObject({ kind: 'issue', id: 'issue:WEB-12', key: 'WEB-12', title: 'Issue 12', projectName: 'Website', href: '/acme/browse/WEB-12' });
  });

  it('hold 5 issues and a View all row only when there are more', () => {
    const five = buildGroups({ ...empty, text: 'x', issues: { items: range(5, issue), total: 5 } })[0]!.rows;
    const more = buildGroups({ ...empty, text: 'x', issues: { items: range(5, issue), total: 9 } })[0]!.rows;
    expect(five.map((r) => r.kind)).toEqual(Array(5).fill('issue'));
    expect(more.map((r) => r.kind)).toEqual([...Array(5).fill('issue'), 'all-issues']);
    expect(more.at(-1)).toMatchObject({ id: 'all-issues', href: '/acme/search?q=x' });
  });

  it('cut a page that holds more than 5 to 5', () => {
    expect(buildGroups({ ...empty, text: 'x', issues: { items: range(8, issue), total: 8 } })[0]!.rows.filter((r) => r.kind === 'issue')).toHaveLength(5);
  });

  it('hold 5 projects and View all projects when there are more', () => {
    const rows = buildGroups({ ...empty, text: 'p', projects: { items: range(5, (n) => proj(`P${n}`)), total: 6 } })[0]!.rows;
    expect(rows.at(-1)).toMatchObject({ kind: 'all-projects', href: '/acme/projects?q=x' });
  });

  it('leave out View all when it has nowhere to go', () => {
    const rows = buildGroups({ ...empty, text: 'x', allIssuesHref: null, issues: { items: range(5, issue), total: 9 } })[0]!.rows;
    expect(rows.some((r) => r.kind === 'all-issues')).toBe(false);
  });

  it('hold up to 5 pages', () => {
    const rows = buildGroups({ ...empty, text: 'x', pages: range(8, (n) => page(`P${n}`)) })[0]!.rows;
    expect(rows).toHaveLength(5);
    expect(rows[0]).toMatchObject({ kind: 'page', label: 'P1', area: 'Organization settings' });
  });

  it('give every row its own id', () => {
    const groups = buildGroups({ ...empty, text: 'x', issues: { items: range(5, issue), total: 9 }, projects: { items: [proj('A')], total: 1 }, pages: [page('Members')] });
    const ids = flatRows(groups).map((r) => r.id);
    expect(new Set(ids).size).toBe(ids.length);
  });
});

describe('flat rows and the highlight (Requirement 4)', () => {
  it('walk every row of every group in order', () => {
    const groups = buildGroups({ ...empty, text: 'x', issues: { items: [issue(1)], total: 1 }, projects: { items: [proj('A')], total: 1 } });
    expect(flatRows(groups).map((r) => r.kind)).toEqual(['issue', 'project']);
  });

  it('moves down and wraps from the last to the first', () => {
    expect(moveHighlight(3, 0, 'ArrowDown')).toBe(1);
    expect(moveHighlight(3, 2, 'ArrowDown')).toBe(0);
  });

  it('moves up and wraps from the first to the last', () => {
    expect(moveHighlight(3, 2, 'ArrowUp')).toBe(1);
    expect(moveHighlight(3, 0, 'ArrowUp')).toBe(2);
  });

  it('starts from the ends when nothing is highlighted', () => {
    expect(moveHighlight(3, -1, 'ArrowDown')).toBe(0);
    expect(moveHighlight(3, -1, 'ArrowUp')).toBe(2);
  });

  it('goes to the first and last row with Home and End', () => {
    expect(moveHighlight(4, 2, 'Home')).toBe(0);
    expect(moveHighlight(4, 1, 'End')).toBe(3);
  });

  it('has no highlight with no rows', () => {
    for (const key of ['ArrowDown', 'ArrowUp', 'Home', 'End'] as const) {
      expect(moveHighlight(0, 0, key)).toBe(-1);
    }
  });
});

describe('matching text', () => {
  it('splits a text at the words typed, ignoring case', () => {
    expect(matchParts('Fix Checkout bug', 'checkout')).toEqual([
      { text: 'Fix ', match: false },
      { text: 'Checkout', match: true },
      { text: ' bug', match: false },
    ]);
  });

  it('matches each word, and every place it is', () => {
    expect(matchParts('ab cd ab', 'ab cd').map((p) => `${p.match ? '*' : ''}${p.text}`)).toEqual(['*ab', ' ', '*cd', ' ', '*ab']);
  });

  it('is one plain part with no match or no text to match', () => {
    expect(matchParts('Website', 'zzz')).toEqual([{ text: 'Website', match: false }]);
    expect(matchParts('Website', '  ')).toEqual([{ text: 'Website', match: false }]);
    expect(matchParts('', 'x')).toEqual([]);
  });

  it('treats the typed text as text, not a pattern', () => {
    expect(matchParts('a.b (c) [d]', '.b (c)')).toEqual([
      { text: 'a', match: false },
      { text: '.b', match: true },
      { text: ' ', match: false },
      { text: '(c)', match: true },
      { text: ' [d]', match: false },
    ]);
    expect(() => matchParts('x', '[')).not.toThrow();
  });
});

describe('where Enter goes with no row to open (Requirement 5.3)', () => {
  it("is the open project's issues with the text, inside a project", () => {
    expect(fallbackHref('checkout', organization, project)).toBe('/acme/projects/WEB/issues?q=checkout');
  });

  it('is the Search results page elsewhere in an organization', () => {
    expect(fallbackHref('checkout', organization, null)).toBe('/acme/search?q=checkout');
  });

  it('trims and encodes the text', () => {
    expect(fallbackHref('  a&b c ', organization, null)).toBe('/acme/search?q=a%26b%20c');
  });

  it('is nothing for an empty text or with nowhere to go', () => {
    expect(fallbackHref('', organization, project)).toBeNull();
    expect(fallbackHref('   ', organization, null)).toBeNull();
    expect(fallbackHref('x', null, null)).toBeNull();
  });

  it('has View all projects at the Projects page with the text', () => {
    expect(allProjectsHref('web site', organization)).toBe('/acme/projects?q=web%20site');
    expect(allProjectsHref('', organization)).toBeNull();
    expect(allProjectsHref('x', null)).toBeNull();
  });

  it("has a project's Issues address, as the sidebar's", () => {
    expect(projectIssuesHref('WEB', organization)).toBe('/acme/projects/WEB/issues');
  });
});
