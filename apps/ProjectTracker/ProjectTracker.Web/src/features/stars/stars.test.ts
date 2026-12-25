import { afterEach, describe, expect, it, vi } from 'vitest';
import { clearCsrfToken } from '../../api/csrf';
import { ApiError } from '../../api/errors';
import { listStarredProjects, starProject, unstarProject, type StarredProjectDto } from '../../api/stars';
import { jsonResponse, mockFetch } from '../../api/testing';
import { sidebarProjects, SIDEBAR_PROJECTS, type SidebarProjectRef } from './sidebarProjects';
import { starErrorText, starredProjectsQueryOptions, withoutStar, withStar } from './starsQuery';

const ok = (data: unknown) => () => jsonResponse(200, { data, success: true, message: 'Success', statusCode: 200 });
const star = (key: string, starredAt = '2026-12-20T10:00:00.000Z'): StarredProjectDto => ({ projectId: `id-${key}`, key, name: `Project ${key}`, starredAt });
const ref = (key: string): SidebarProjectRef => ({ id: `id-${key}`, key, name: `Project ${key}` });

describe('the stars API (GU-122)', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('lists the starred projects', async () => {
    mockFetch({ '/api/stars/projects': [ok([star('WEB')])] });
    expect(await listStarredProjects()).toEqual([star('WEB')]);
  });

  it('stars with PUT and removes with DELETE, by the project id', async () => {
    clearCsrfToken();
    const mock = mockFetch({
      '/auth/csrf': [() => jsonResponse(200, { token: 't' })],
      '/api/stars/projects/id-WEB': [ok(star('WEB')), ok(null)],
    });
    await starProject('id-WEB');
    await unstarProject('id-WEB');
    const calls = mock.mock.calls.filter((c) => String(c[0]).startsWith('/api/'));
    expect(calls.map((c) => (c[1] as RequestInit).method)).toEqual(['PUT', 'DELETE']);
    clearCsrfToken();
  });
});

describe('the stars query', () => {
  it('has the organization in its key (Q9 of GU-169)', () => {
    expect(starredProjectsQueryOptions('org-1').queryKey).toEqual(['stars', 'org-1']);
    expect(starredProjectsQueryOptions('org-1').queryKey).not.toEqual(starredProjectsQueryOptions('org-2').queryKey);
  });
});

describe('the optimistic list (Requirement 2.4)', () => {
  const now = new Date('2026-12-24T15:00:00.000Z');

  it('adds a new star at the end, as the newest', () => {
    const list = withStar([star('A')], { projectId: 'id-B', key: 'B', name: 'Project B' }, now);
    expect(list.map((s) => s.key)).toEqual(['A', 'B']);
    expect(list[1]!.starredAt).toBe('2026-12-24T15:00:00.000Z');
  });

  it('keeps a star that is already there unchanged', () => {
    const list = [star('A', '2026-01-01T00:00:00.000Z')];
    expect(withStar(list, { projectId: 'id-A', key: 'A', name: 'Project A' }, now)).toEqual(list);
  });

  it('removes a star, and nothing when it is not there', () => {
    expect(withoutStar([star('A'), star('B')], 'id-A').map((s) => s.key)).toEqual(['B']);
    expect(withoutStar([star('A')], 'id-Z').map((s) => s.key)).toEqual(['A']);
  });

  it('does not change the list it was given (the old list comes back on a refusal)', () => {
    const list = [star('A')];
    withStar(list, { projectId: 'id-B', key: 'B', name: 'B' }, now);
    withoutStar(list, 'id-A');
    expect(list.map((s) => s.key)).toEqual(['A']);
  });
});

describe('the message when a star cannot change', () => {
  it("is the API's reason for a refusal (the limit, a project gone)", () => {
    const limit = new ApiError({ status: 400, message: 'You can star up to 100 projects. Remove a star first.' });
    expect(starErrorText(limit)).toBe('You can star up to 100 projects. Remove a star first.');
    expect(starErrorText(new ApiError({ status: 404, message: 'This project is no longer available.' }))).toBe('This project is no longer available.');
  });

  it('is a retry for anything else', () => {
    expect(starErrorText(new ApiError({ status: 500, message: 'Internal error' }))).toBe('Could not change the star. Try again.');
    expect(starErrorText(new ApiError({ status: 0, message: 'Could not reach the API' }))).toBe('Could not change the star. Try again.');
    expect(starErrorText(new Error('boom'))).toBe('Could not change the star. Try again.');
  });
});

describe("the sidebar's Projects (Requirement 3)", () => {
  it('shows the starred projects first, in their order, then the recent ones not starred', () => {
    const rows = sidebarProjects([ref('S2'), ref('S1')], [ref('R1'), ref('S1'), ref('R2')]);
    expect(rows.map((r) => `${r.starred ? '*' : ''}${r.project.key}`)).toEqual(['*S2', '*S1', 'R1', 'R2']);
  });

  it('shows 5 in all', () => {
    expect(SIDEBAR_PROJECTS).toBe(5);
    const rows = sidebarProjects([ref('S1'), ref('S2')], [ref('R1'), ref('R2'), ref('R3'), ref('R4')]);
    expect(rows.map((r) => r.project.key)).toEqual(['S1', 'S2', 'R1', 'R2', 'R3']);
  });

  it('shows only starred ones when there are 5 or more', () => {
    const starred = ['A', 'B', 'C', 'D', 'E', 'F'].map(ref);
    expect(sidebarProjects(starred, [ref('R1')]).map((r) => r.project.key)).toEqual(['A', 'B', 'C', 'D', 'E']);
  });

  it('is the recent ones alone with no star (and while the stars load), or nothing with neither', () => {
    expect(sidebarProjects([], [ref('R1'), ref('R2')]).map((r) => r.starred)).toEqual([false, false]);
    expect(sidebarProjects([], [])).toEqual([]);
  });
});
