import { describe, expect, it } from 'vitest';
import { forgetProject, MAX_RECENT_PROJECTS, parseRecent, recentStorageKey, rememberProject, type RecentProject } from './recentProjects';

const project = (key: string, name = `Project ${key}`): RecentProject => ({ key, name });

describe('recent projects (GU-113)', () => {
  it('puts the project opened last first', () => {
    expect(rememberProject([project('A'), project('B')], project('C')).map((p) => p.key)).toEqual(['C', 'A', 'B']);
  });

  it('moves a project opened again to the front, once, whatever the case of its key', () => {
    expect(rememberProject([project('A'), project('B')], project('b')).map((p) => p.key)).toEqual(['b', 'A']);
  });

  it('keeps the name the project has now', () => {
    expect(rememberProject([project('A', 'Old name')], project('A', 'New name'))).toEqual([project('A', 'New name')]);
  });

  it('keeps only the most recent five', () => {
    const six = ['A', 'B', 'C', 'D', 'E', 'F'].reduce<RecentProject[]>((list, key) => rememberProject(list, project(key)), []);
    expect(six).toHaveLength(MAX_RECENT_PROJECTS);
    expect(six.map((p) => p.key)).toEqual(['F', 'E', 'D', 'C', 'B']);
  });

  it('forgets a project by key, in any case', () => {
    expect(forgetProject([project('A'), project('B')], 'a').map((p) => p.key)).toEqual(['B']);
  });

  it('reads what was stored, and an empty list for anything else', () => {
    expect(parseRecent(JSON.stringify([project('A')]))).toEqual([project('A')]);
    expect(parseRecent(null)).toEqual([]);
    expect(parseRecent('not json')).toEqual([]);
    expect(parseRecent('{"key":"A"}')).toEqual([]);
    expect(parseRecent(JSON.stringify([{ key: 'A' }, { key: '', name: 'x' }, project('B')]))).toEqual([project('B')]);
  });

  it('keeps each person’s list per organization', () => {
    expect(recentStorageKey('u1', 'o1')).not.toBe(recentStorageKey('u1', 'o2'));
    expect(recentStorageKey('u1', 'o1')).not.toBe(recentStorageKey('u2', 'o1'));
  });
});
