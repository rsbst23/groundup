import type { ListFilter } from '../list/listFilters';
import { issuePriorityOptions, issueStatusOptions, issueTypeOptions, type IssueOption } from './issueLabels';

const options = (choices: IssueOption[]) => choices.map((choice) => ({ value: String(choice.value), label: choice.label }));

/**
 * The issue list's column filters (GU-92B, D4): the address parameter, the API's field and the kind. The route
 * builds the address schema from them and the page's columns name them; Key has none (the search covers it).
 */
export const issueFilters = [
  { kind: 'values', param: 'type', field: 'type', label: 'Type', options: options(issueTypeOptions) },
  { kind: 'contains', param: 'title', field: 'title', label: 'Title' },
  { kind: 'values', param: 'status', field: 'status', label: 'Status', options: options(issueStatusOptions) },
  { kind: 'values', param: 'priority', field: 'priority', label: 'Priority', options: options(issuePriorityOptions) },
  { kind: 'member', param: 'assignee', field: 'assigneeId', label: 'Assignee' },
  { kind: 'range', param: 'due', field: 'dueDate', label: 'Due', type: 'date' },
  { kind: 'flag', param: 'flagged', field: 'isFlagged', label: 'Flagged', yes: 'Flagged', no: 'Not flagged' },
  { kind: 'range', param: 'updated', field: 'updatedAt', label: 'Updated', type: 'timestamp' },
  // GU-40: the project's areas, supplied by the page (last, so For you's picks keep their places)
  { kind: 'choice', param: 'area', field: 'areaId', label: 'Area', none: 'No area' },
] as const satisfies readonly ListFilter[];
