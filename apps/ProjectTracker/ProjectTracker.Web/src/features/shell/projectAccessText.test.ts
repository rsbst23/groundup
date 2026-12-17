import { describe, expect, it } from 'vitest';
import { ProjectAccessLevel } from '../../api/projects';
import { accessLevelOfRole, projectAccessHelp, projectAccessLabel } from './projectAccessText';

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

describe('the access level an implicit role means (GU-113)', () => {
  it('reads no role as Private, the Viewer as Limited and the Member as Open', () => {
    expect(accessLevelOfRole(null)).toBe(ProjectAccessLevel.Private);
    expect(accessLevelOfRole(undefined)).toBe(ProjectAccessLevel.Private);
    expect(accessLevelOfRole('Project Viewer')).toBe(ProjectAccessLevel.Limited);
    expect(accessLevelOfRole('Project Member')).toBe(ProjectAccessLevel.Open);
  });

  it('calls any other role custom, so the page does not claim a level it does not have', () => {
    expect(accessLevelOfRole('Case Viewer')).toBe('custom');
  });
});