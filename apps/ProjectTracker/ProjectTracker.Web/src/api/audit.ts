import type { ListState } from '../features/list/listSearch';
import { auditFilters } from '../features/audit/auditFilters';
import { apiFetch } from './client';
import { listPath, pagedPath, type PaginatedData } from './paging';
import { segment } from './query';

/** One entry of the audit log (GU-39). */
export interface AuditEntryDto {
  id: string;
  eventId: string;
  tenantId: string | null;
  userId: string | null;
  /** Their name at the time. */
  userName: string | null;
  occurredAt: string;
  correlationId: string | null;
  recordType: string | null;
  recordId: string | null;
  /** The record's label at the time (`WEB-12`). */
  recordLabel: string | null;
  /** `created`, `updated`, `deleted`, or a manual action (`project.key-changed`). */
  action: string;
  /** A sentence for a manual entry ("changed the project key from WS to WEB"). */
  description: string | null;
  /** The record (created), its changes (updated: `[{ field, oldValue, newValue }]`), or a manual entry's details. */
  values: unknown;
}

/** A changed field in an `updated` entry. */
export interface FieldChange {
  field: string;
  oldValue: unknown;
  newValue: unknown;
}

/** The audit log's page size. */
export const AUDIT_PAGE_SIZE = 25;

/** GET /api/audit: the entries `audit.read` allows, newest first unless sorted. */
export async function listAudit(state: ListState, signal?: AbortSignal): Promise<PaginatedData<AuditEntryDto>> {
  return (await apiFetch<PaginatedData<AuditEntryDto>>(listPath('/api/audit', state, AUDIT_PAGE_SIZE, { filters: auditFilters }), { signal })).data;
}

/** GET /api/issues/{key}/history: the issue's entries, oldest first (the first 100). 404 like the issue. */
export async function issueHistory(key: string, signal?: AbortSignal): Promise<PaginatedData<AuditEntryDto>> {
  return (await apiFetch<PaginatedData<AuditEntryDto>>(pagedPath(`/api/issues/${segment(key)}/history`, 1, 100), { signal })).data;
}