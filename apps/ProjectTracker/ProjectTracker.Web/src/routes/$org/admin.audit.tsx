import { createFileRoute } from '@tanstack/react-router';
import { AuditPage } from '../../features/audit/AuditPage';
import { auditFilters } from '../../features/audit/auditFilters';
import { listSearchSchemaFor } from '../../features/list/listSearch';

/** An organization's audit log (GU-39). */
export const Route = createFileRoute('/$org/admin/audit')({
  validateSearch: listSearchSchemaFor(auditFilters),
  component: AuditPage,
});