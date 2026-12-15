import { createFileRoute } from '@tanstack/react-router';
import { PoliciesPage } from '../../features/policies/PoliciesPage';
import { listSearchSchema } from '../../features/list/listSearch';

/** The policies of an organization (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/admin/policies/')({
  validateSearch: listSearchSchema,
  component: PoliciesPage,
});
