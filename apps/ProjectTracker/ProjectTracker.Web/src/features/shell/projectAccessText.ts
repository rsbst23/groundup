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
