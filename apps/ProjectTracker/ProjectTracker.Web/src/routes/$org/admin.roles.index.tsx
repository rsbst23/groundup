import { createFileRoute } from '@tanstack/react-router';
import { RolesPage } from '../../features/roles/RolesPage';
import { listSearchSchema } from '../../features/list/listSearch';

/** The roles of an organization (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/admin/roles/')({
  validateSearch: listSearchSchema,
  component: RolesPage,
});
