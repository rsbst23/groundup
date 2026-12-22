import type { ListFilter } from '../list/listFilters';

/** The Audit log's column filters (GU-39): who, what, which record and when, and the request's correlation ID. */
export const auditFilters = [
  { kind: 'range', param: 'when', field: 'occurredAt', label: 'When', type: 'timestamp' },
  { kind: 'contains', param: 'who', field: 'userName', label: 'Who' },
  { kind: 'contains', param: 'action', field: 'action', label: 'Action' },
  { kind: 'contains', param: 'type', field: 'recordType', label: 'Record type' },
  { kind: 'contains', param: 'record', field: 'recordLabel', label: 'Record' },
  { kind: 'contains', param: 'correlation', field: 'correlationId', label: 'Correlation ID' },
] as const satisfies readonly ListFilter[];