import { createFileRoute } from '@tanstack/react-router';
import { PoliciesPage } from '../../features/policies/PoliciesPage';
import { listSearchSchema } from '../../features/list/listSearch';

/** The policies of System (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/system/admin/policies/')({
  validateSearch: listSearchSchema,
  component: PoliciesPage,
});
