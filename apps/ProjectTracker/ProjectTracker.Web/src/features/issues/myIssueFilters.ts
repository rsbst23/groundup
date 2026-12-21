import type { ListFilter } from '../list/listFilters';
import { issueFilters } from './issueFilters';

const [type, title, status, priority, , due, flagged, updated] = issueFilters;

/**
 * For you's column filters (GU-92D): the issue list's, without Assignee (the list is the viewer's own issues) and
 * with Project, the project's name containing the text (the API's nested `projectName`).
 */
export const myIssueFilters = [
  { kind: 'contains', param: 'project', field: 'projectName', label: 'Project' },
  type,
  title,
  status,
  priority,
  due,
  flagged,
  updated,
] as const satisfies readonly ListFilter[];
