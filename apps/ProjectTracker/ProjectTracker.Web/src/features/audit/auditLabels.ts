import type { AuditEntryDto, FieldChange } from '../../api/audit';

/** Who did it, in words: their name at the time, else the start of their id, else the system. */
export function auditWho(entry: Pick<AuditEntryDto, 'userName' | 'userId'>): string {
  return entry.userName ?? (entry.userId ? `user ${entry.userId.slice(0, 8)}` : 'System');
}

const actionLabels: Record<string, string> = { created: 'Created', updated: 'Updated', deleted: 'Deleted' };

/** An action in words: the three record actions, else the manual action's name as it is (`project.key-changed`). */
export function auditActionLabel(action: string): string {
  return actionLabels[action] ?? action;
}

/** The changes of an `updated` entry; none for another. */
export function changesOf(entry: Pick<AuditEntryDto, 'action' | 'values'>): FieldChange[] {
  return entry.action === 'updated' && Array.isArray(entry.values) ? (entry.values as FieldChange[]) : [];
}

/**
 * A short summary for the Audit log's Details column: a manual entry's sentence, the changed fields of an update
 * ("changed priority, status"), or nothing.
 */
export function auditSummary(entry: AuditEntryDto): string {
  if (entry.description) {
    return entry.description;
  }
  const fields = changesOf(entry).map((c) => c.field);
  return fields.length ? `changed ${fields.join(', ')}` : '';
}