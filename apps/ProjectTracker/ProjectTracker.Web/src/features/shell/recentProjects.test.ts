import { describe, expect, it } from 'vitest';
import { forgetProject, MAX_RECENT_PROJECTS, parseRecent, recentStorageKey, rememberProject, type RecentProject } from './recentProjects';

const project = (key: string, name = `Project ${key}`, id = `id-${key}`): RecentProject => ({ id, key, name });

describe('recent projects (GU-113)', () => {
  it('puts the project opened last first', () => {
    expect(rememberProject([project('A'), project('B')], project('C')).map((p) => p.key)).toEqual(['C', 'A', 'B']);
  });

  it('moves a project opened again to the front, once', () => {
    expect(rememberProject([project('A'), project('B')], project('B')).map((p) => p.key)).toEqual(['B', 'A']);
  });

  it('is one entry for a project opened under its old key and again under its new one', () => {
    const before = [project('SB', 'Sidebar Test', 'p1'), project('RS', 'Renamed Shop', 'p2')];

    const after = rememberProject(before, project('SD', 'Sidebar Test', 'p1'));

    expect(after.map((p) => p.key)).toEqual(['SD', 'RS']);
  });

  it('keeps two projects apart when one reuses the key of the other', () => {
    const after = rememberProject([project('CT', 'Cache Test', 'old')], project('CT', 'Fresh Project', 'new'));

    expect(after.map((p) => p.name)).toEqual(['Fresh Project', 'Cache Test']);
  });

  it('keeps only the most recent five', () => {
    const six = ['A', 'B', 'C', 'D', 'E', 'F'].reduce<RecentProject[]>((list, key) => rememberProject(list, project(key)), []);
    expect(six).toHaveLength(MAX_RECENT_PROJECTS);
    expect(six.map((p) => p.key)).toEqual(['F', 'E', 'D', 'C', 'B']);
  });

  it('forgets a project by id', () => {
    expect(forgetProject([project('A'), project('B')], 'id-A').map((p) => p.key)).toEqual(['B']);
    expect(forgetProject([project('A')], 'a')).toHaveLength(1);
  });

  it('reads what was stored, and an empty list for anything else', () => {
    expect(parseRecent(JSON.stringify([project('A')]))).toEqual([project('A')]);
    expect(parseRecent(null)).toEqual([]);
    expect(parseRecent('not json')).toEqual([]);
    expect(parseRecent('{"key":"A"}')).toEqual([]);
    expect(parseRecent(JSON.stringify([{ key: 'A', name: 'x' }, { id: 'i', key: '', name: 'x' }, project('B')]))).toEqual([project('B')]);
  });

  it('drops entries kept before projects were remembered by id', () => {
    expect(parseRecent(JSON.stringify([{ key: 'SB', name: 'Sidebar Test' }]))).toEqual([]);
  });

  it('keeps each person’s list per organization', () => {
    expect(recentStorageKey('u1', 'o1')).not.toBe(recentStorageKey('u1', 'o2'));
    expect(recentStorageKey('u1', 'o1')).not.toBe(recentStorageKey('u2', 'o1'));
  });
});