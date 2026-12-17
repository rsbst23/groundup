import { describe, expect, it } from 'vitest';
import { ProjectAccessLevel } from '../../api/projects';
import { projectAccessHelp, projectAccessLabel } from './projectAccessText';

describe('project access texts (GU-113)', () => {
  it('names the three levels, and Private for a project that says nothing', () => {
    expect(projectAccessLabel(ProjectAccessLevel.Private)).toBe('Private');
    expect(projectAccessLabel(ProjectAccessLevel.Limited)).toBe('Limited');
    expect(projectAccessLabel(ProjectAccessLevel.Open)).toBe('Open');
    expect(projectAccessLabel(undefined)).toBe('Private');
  });

  it('says what each level gives the organization’s members', () => {
    expect(projectAccessHelp(ProjectAccessLevel.Private)).toContain('Only people with a role');
    expect(projectAccessHelp(ProjectAccessLevel.Limited)).toContain('read');
    expect(projectAccessHelp(ProjectAccessLevel.Open)).toContain('work in it');
  });
});
