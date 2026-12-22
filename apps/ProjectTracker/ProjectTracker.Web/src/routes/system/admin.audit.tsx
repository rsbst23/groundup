import { createFileRoute } from '@tanstack/react-router';
import { AuditPage } from '../../features/audit/AuditPage';
import { auditFilters } from '../../features/audit/auditFilters';
import { listSearchSchemaFor } from '../../features/list/listSearch';

/** Every audit entry, for System Admins (GU-39). */
export const Route = createFileRoute('/system/admin/audit')({
  validateSearch: listSearchSchemaFor(auditFilters),
  component: AuditPage,
});