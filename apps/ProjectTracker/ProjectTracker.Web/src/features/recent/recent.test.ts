import { describe, expect, it } from 'vitest';
import {
  forget,
  MAX_RECENT,
  parseRecentIssues,
  parseRecentProjects,
  recentIssuesKey,
  recentProjectsKey,
  remember,
  type RecentIssue,
  type RecentProject,
} from './recentStore';
import { timeAgo, viewedText } from './timeAgo';

const project = (key: string, name = `Project ${key}`, id = `id-${key}`, viewedAt = 1): RecentProject => ({ id, key, name, viewedAt });
const issue = (key: string, title = `Issue ${key}`, id = `id-${key}`, viewedAt = 1): RecentIssue => ({ id, key, title, projectName: 'Website', viewedAt });

describe('recent projects (GU-113, GU-122)', () => {
  it('puts the project opened last first', () => {
    expect(remember([project('A'), project('B')], project('C')).map((p) => p.key)).toEqual(['C', 'A', 'B']);
  });

  it('moves a project opened again to the front, once, with its new time', () => {
    const after = remember([project('A'), project('B', 'Project B', 'id-B', 1)], project('B', 'Project B', 'id-B', 99));
    expect(after.map((p) => `${p.key}@${p.viewedAt}`)).toEqual(['B@99', 'A@1']);
  });

  it('is one entry for a project opened under its old key and again under its new one', () => {
    const after = remember([project('SB', 'Sidebar Test', 'p1'), project('RS', 'Renamed Shop', 'p2')], project('SD', 'Sidebar Test', 'p1'));
    expect(after.map((p) => p.key)).toEqual(['SD', 'RS']);
  });

  it('keeps two projects apart when one reuses the key of the other', () => {
    expect(remember([project('CT', 'Cache Test', 'old')], project('CT', 'Fresh Project', 'new')).map((p) => p.name)).toEqual(['Fresh Project', 'Cache Test']);
  });

  it('keeps the most recent 20 (the sidebar shows 5 of them)', () => {
    const many = Array.from({ length: 25 }, (_, i) => `P${i}`).reduce<RecentProject[]>((list, key) => remember(list, project(key)), []);
    expect(MAX_RECENT).toBe(20);
    expect(many).toHaveLength(20);
    expect(many[0]!.key).toBe('P24');
    expect(many.at(-1)!.key).toBe('P5');
  });

  it('forgets a project by id', () => {
    expect(forget([project('A'), project('B')], 'id-A').map((p) => p.key)).toEqual(['B']);
    expect(forget([project('A')], 'a')).toHaveLength(1);
  });

  it('reads what was stored, and an empty list for anything else', () => {
    expect(parseRecentProjects(JSON.stringify([project('A')]))).toEqual([project('A')]);
    expect(parseRecentProjects(null)).toEqual([]);
    expect(parseRecentProjects('not json')).toEqual([]);
    expect(parseRecentProjects('{"key":"A"}')).toEqual([]);
    expect(parseRecentProjects(JSON.stringify([{ key: 'A', name: 'x' }, { id: 'i', key: '', name: 'x' }, project('B')]))).toEqual([project('B')]);
  });

  it('reads a list kept before times were, with the time 0', () => {
    expect(parseRecentProjects(JSON.stringify([{ id: 'p1', key: 'WEB', name: 'Website' }]))).toEqual([{ id: 'p1', key: 'WEB', name: 'Website', viewedAt: 0 }]);
  });

  it('drops entries kept before projects were remembered by id', () => {
    expect(parseRecentProjects(JSON.stringify([{ key: 'SB', name: 'Sidebar Test' }]))).toEqual([]);
  });

  it("keeps each person's list per organization, apart from their issues", () => {
    expect(recentProjectsKey('u1', 'o1')).toBe('project-tracker.recent-projects.u1.o1');
    expect(recentProjectsKey('u1', 'o1')).not.toBe(recentProjectsKey('u1', 'o2'));
    expect(recentProjectsKey('u1', 'o1')).not.toBe(recentProjectsKey('u2', 'o1'));
    expect(recentIssuesKey('u1', 'o1')).not.toBe(recentProjectsKey('u1', 'o1'));
  });
});

describe('recent issues (GU-122)', () => {
  it('puts the issue opened last first, by id, with its key and title as now', () => {
    const after = remember([issue('WEB-1'), issue('WEB-2')], issue('NEW-1', 'Renamed', 'id-WEB-1', 5));
    expect(after.map((i) => `${i.key} ${i.title}`)).toEqual(['NEW-1 Renamed', 'WEB-2 Issue WEB-2']);
  });

  it('reads what was stored; an entry with no id, key or title is dropped; a missing project name is empty', () => {
    const stored = [issue('WEB-1'), { id: 'x', key: 'WEB-2' }, { id: 'y', key: 'WEB-3', title: 'T' }];
    expect(parseRecentIssues(JSON.stringify(stored))).toEqual([issue('WEB-1'), { id: 'y', key: 'WEB-3', title: 'T', projectName: '', viewedAt: 0 }]);
    expect(parseRecentIssues('[1, null, "a"]')).toEqual([]);
  });

  it('keeps 20 when more were stored', () => {
    const stored = Array.from({ length: 30 }, (_, n) => issue(`WEB-${n + 1}`));
    expect(parseRecentIssues(JSON.stringify(stored))).toHaveLength(20);
  });
});

describe('time ago', () => {
  const now = Date.UTC(2026, 11, 24, 15, 0, 0);
  const ago = (ms: number) => timeAgo(now - ms, now, 'en');
  const minute = 60_000;

  it('is just now under a minute', () => {
    expect(ago(0)).toBe('just now');
    expect(ago(59_000)).toBe('just now');
  });

  it('counts minutes, hours, days, weeks, months and years', () => {
    expect(ago(minute)).toBe('1 minute ago');
    expect(ago(5 * minute)).toBe('5 minutes ago');
    expect(ago(3 * 60 * minute)).toBe('3 hours ago');
    expect(ago(24 * 60 * minute)).toBe('yesterday');
    expect(ago(3 * 24 * 60 * minute)).toBe('3 days ago');
    expect(ago(14 * 24 * 60 * minute)).toBe('2 weeks ago');
    expect(ago(60 * 24 * 60 * minute)).toBe('2 months ago');
    expect(ago(400 * 24 * 60 * minute)).toBe('last year');
  });

  it('is earlier for an entry kept before times were, and never in the future', () => {
    expect(timeAgo(0, now, 'en')).toBe('earlier');
    expect(timeAgo(now + 10 * minute, now, 'en')).toBe('just now');
  });

  it('says Viewed', () => {
    expect(viewedText(now - 5 * minute, now, 'en')).toBe('Viewed 5 minutes ago');
  });
});
