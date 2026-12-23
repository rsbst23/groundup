import type { IssueChanges, IssueDto, IssuePriority, IssueStatus, IssueType, ScopePersonDto } from '../../api/issues';

/** The fields a form shows its own errors under; the API's names. */
export const ISSUE_FIELDS = [
  'title',
  'description',
  'type',
  'status',
  'priority',
  'assigneeId',
  'areaId',
  'estimateHours',
  'storyPoints',
  'dueDate',
] as const;

export const TITLE_MAX = 255;
export const DESCRIPTION_MAX = 10_000;

/** An issue as the form edits it: numbers as typed, so a half-typed value stays as it is. */
export interface IssueForm {
  title: string;
  description: string;
  type: IssueType;
  status: IssueStatus;
  priority: IssuePriority;
  assignee: ScopePersonDto | null;
  /** The area's id, or null for none (GU-40). */
  areaId: string | null;
  estimateHours: string;
  storyPoints: string;
  /** `YYYY-MM-DD`, or empty. */
  dueDate: string;
  isFlagged: boolean;
}

/** The form for a stored issue. */
export function formOf(issue: IssueDto): IssueForm {
  return {
    title: issue.title,
    description: issue.description ?? '',
    type: issue.type,
    status: issue.status,
    priority: issue.priority,
    assignee: issue.assigneeId ? { userId: issue.assigneeId, displayName: issue.assigneeName ?? '' } : null,
    areaId: issue.areaId,
    estimateHours: issue.estimateHours === null ? '' : String(issue.estimateHours),
    storyPoints: issue.storyPoints === null ? '' : String(issue.storyPoints),
    dueDate: issue.dueDate ?? '',
    isFlagged: issue.isFlagged,
  };
}

/** A typed number, or null when empty. Text that is not a number goes to the API as it is, which names the field. */
function numberOrNull(text: string): number | null {
  const trimmed = text.trim();
  return trimmed === '' ? null : Number(trimmed);
}

/** What saving the form sends: every field, trimmed, empty ones as null. */
export function changesOf(form: IssueForm): IssueChanges {
  return {
    title: form.title.trim(),
    description: form.description.trim() || null,
    type: form.type,
    status: form.status,
    priority: form.priority,
    assigneeId: form.assignee?.userId ?? null,
    areaId: form.areaId,
    estimateHours: numberOrNull(form.estimateHours),
    storyPoints: numberOrNull(form.storyPoints),
    dueDate: form.dueDate.trim() || null,
    isFlagged: form.isFlagged,
  };
}

/** Whether a person's name contains the typed text, ignoring case (any name matches an empty box). */
export function matchesTyped(person: ScopePersonDto, typed: string): boolean {
  const text = typed.trim().toLocaleLowerCase();
  return text === '' || person.displayName.toLocaleLowerCase().includes(text);
}

/**
 * The project the Create dialog starts on (D13): the one it was opened for (a project's list, or the project the tab
 * is in), else the most recently opened one the person may still open, else the first of the list. Null without
 * projects.
 */
export function defaultProjectId(
  projects: readonly { id: string }[],
  preset: string | null,
  recent: readonly { id: string }[],
): string | null {
  const open = new Set(projects.map((p) => p.id));
  if (preset !== null && open.has(preset)) {
    return preset;
  }
  return recent.find((p) => open.has(p.id))?.id ?? projects[0]?.id ?? null;
}

/** Whether saving the form would change the issue (Save and Cancel are enabled only then). */
export function isChanged(form: IssueForm, issue: IssueDto): boolean {
  const now = changesOf(form);
  const stored = changesOf(formOf(issue));
  return (Object.keys(now) as (keyof IssueChanges)[]).some((field) => now[field] !== stored[field]);
}
