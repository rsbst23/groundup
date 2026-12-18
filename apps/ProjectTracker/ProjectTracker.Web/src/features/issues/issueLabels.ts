import { IssuePriority, IssueStatus, IssueType } from '../../api/issues';

/** A choice of a select: the API's number and its label. */
export interface IssueOption {
  value: number;
  label: string;
}

function labeller(labels: Record<number, string>): (value: number) => string {
  return (value) => labels[value] ?? `Unknown (${value})`;
}

function optionsOf(values: Record<string, number>, label: (value: number) => string): IssueOption[] {
  return Object.values(values).map((value) => ({ value, label: label(value) }));
}

export const issueTypeLabel = labeller({ [IssueType.Task]: 'Task', [IssueType.Bug]: 'Bug', [IssueType.Story]: 'Story', [IssueType.Epic]: 'Epic' });

export const issueStatusLabel = labeller({ [IssueStatus.ToDo]: 'To Do', [IssueStatus.InProgress]: 'In Progress', [IssueStatus.Done]: 'Done' });

export const issuePriorityLabel = labeller({
  [IssuePriority.Highest]: 'Highest',
  [IssuePriority.High]: 'High',
  [IssuePriority.Medium]: 'Medium',
  [IssuePriority.Low]: 'Low',
  [IssuePriority.Lowest]: 'Lowest',
});

export const issueTypeOptions = optionsOf(IssueType, issueTypeLabel);
export const issueStatusOptions = optionsOf(IssueStatus, issueStatusLabel);
/** Highest first, as the API orders them. */
export const issuePriorityOptions = optionsOf(IssuePriority, issuePriorityLabel);
