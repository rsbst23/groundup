import { createFileRoute } from '@tanstack/react-router';
import { RoleDetailPage } from '../../../features/roles/RoleDetailPage';
import { roleDetailSearchSchema } from '../../../features/roles/roleSearch';

/** A role of a project (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/projects/$key/admin/roles/$roleId')({
  validateSearch: roleDetailSearchSchema,
  component: RoleDetailPage,
});
