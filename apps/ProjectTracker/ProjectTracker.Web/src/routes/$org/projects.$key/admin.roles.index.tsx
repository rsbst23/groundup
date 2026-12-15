import { createFileRoute } from '@tanstack/react-router';
import { RolesPage } from '../../../features/roles/RolesPage';
import { listSearchSchema } from '../../../features/list/listSearch';

/** The roles of a project (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/projects/$key/admin/roles/')({
  validateSearch: listSearchSchema,
  component: RolesPage,
});
