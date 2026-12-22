import type { AuditEntryDto, FieldChange } from '../../api/audit';
import { auditWho, changesOf } from '../audit/auditLabels';
import { issuePriorityLabel, issueStatusLabel, issueTypeLabel } from './issueLabels';

/** An issue's fields in words, as the form names them (GU-39). */
const fieldLabels: Record<string, string> = {
  title: 'Title',
  type: 'Type',
  status: 'Status',
  priority: 'Priority',
  assigneeName: 'Assignee',
  estimateHours: 'Estimate',
  storyPoints: 'Story points',
  dueDate: 'Due date',
};

/** Fields History never shows: ids and names the server keeps in step with others (the assignee is shown by name). */
const hidden = new Set(['id', 'assigneeId', 'projectId', 'projectName', 'number', 'key', 'reporterId', 'reporterName']);

/** A due date (`yyyy-mm-dd`) as a short local date. */
function day(value: string): string {
  const [year, month, date] = value.split('-').map(Number) as [number, number, number];
  return new Date(year, month - 1, date).toLocaleDateString(undefined, { month: 'short', day: 'numeric', year: 'numeric' });
}

function valueText(field: string, value: unknown): string {
  if (value === null || value === undefined || value === '') {
    return field === 'assigneeName' ? 'Unassigned' : 'none';
  }
  switch (field) {
    case 'type':
      return issueTypeLabel(value as never);
    case 'status':
      return issueStatusLabel(value as never);
    case 'priority':
      return issuePriorityLabel(value as never);
    case 'dueDate':
      return day(String(value));
    case 'estimateHours':
      return `${String(value)} h`;
    default:
      return String(value);
  }
}

/** One change in words: "Priority from High to Lowest", "the description", "flagged it". */
function changeText(change: FieldChange): string | null {
  if (hidden.has(change.field)) {
    return null;
  }
  if (change.field === 'description') {
    return 'the description';
  }
  if (change.field === 'isFlagged') {
    return null;
  }
  const label = fieldLabels[change.field] ?? change.field;
  return `${label} from ${valueText(change.field, change.oldValue)} to ${valueText(change.field, change.newValue)}`;
}

/** A list in words: "A", "A and B", "A, B and C". */
function joined(parts: string[]): string {
  return parts.length <= 1 ? (parts[0] ?? '') : `${parts.slice(0, -1).join(', ')} and ${parts[parts.length - 1]}`;
}

/**
 * An issue's History line (GU-39): "Erin changed Priority from High to Lowest", "Dana created the issue", "Erin flagged
 * the issue". Null for an update that changed nothing shown.
 */
export function issueHistoryLine(entry: AuditEntryDto): { who: string; text: string } | null {
  const who = auditWho(entry);
  switch (entry.action) {
    case 'created':
      return { who, text: 'created the issue' };
    case 'deleted':
      return { who, text: 'deleted the issue' };
    case 'updated': {
      const changes = changesOf(entry);
      const flag = changes.find((c) => c.field === 'isFlagged');
      const parts = changes.map(changeText).filter((t): t is string => t !== null);
      const texts = [
        ...(parts.length ? [`changed ${joined(parts)}`] : []),
        ...(flag ? [flag.newValue === true ? 'flagged the issue' : 'removed the flag'] : []),
      ];
      return texts.length ? { who, text: joined(texts) } : null;
    }
    default:
      return entry.description ? { who, text: entry.description } : null;
  }
}