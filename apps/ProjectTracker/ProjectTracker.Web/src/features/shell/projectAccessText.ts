import { ProjectAccessLevel } from '../../api/projects';

/** What each access level is called and gives (GU-113), as Jira's project access: one text for the lists, one for the settings. */
export function projectAccessLabel(level: ProjectAccessLevel | undefined): string {
  switch (level) {
    case ProjectAccessLevel.Limited:
      return 'Limited';
    case ProjectAccessLevel.Open:
      return 'Open';
    default:
      return 'Private';
  }
}

/** What the level means for the organization's members. */
export function projectAccessHelp(level: ProjectAccessLevel | undefined): string {
  switch (level) {
    case ProjectAccessLevel.Limited:
      return 'Every member of the organization can open the project and read it. Only people with a role change anything.';
    case ProjectAccessLevel.Open:
      return 'Every member of the organization can open the project and work in it.';
    default:
      return 'Only people with a role in the project can open it.';
  }
}

/** The names of the roles the access levels give the organization's members (Project Tracker's built-in roles). */
export const PROJECT_VIEWER_ROLE = 'Project Viewer';
export const PROJECT_MEMBER_ROLE = 'Project Member';

/**
 * The access level an implicit role means: none is Private, Project Viewer is Limited, Project Member is Open.
 * Any other role (someone set one through the framework's Access page) is "custom": the level is not one of the three.
 */
export function accessLevelOfRole(roleName: string | null | undefined): ProjectAccessLevel | 'custom' {
  if (!roleName) {
    return ProjectAccessLevel.Private;
  }
  if (roleName === PROJECT_VIEWER_ROLE) {
    return ProjectAccessLevel.Limited;
  }
  return roleName === PROJECT_MEMBER_ROLE ? ProjectAccessLevel.Open : 'custom';
}