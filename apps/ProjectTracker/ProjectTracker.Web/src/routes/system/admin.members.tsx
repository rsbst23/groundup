import { createFileRoute } from '@tanstack/react-router';
import { SystemMembersPage } from '../../features/systemMembers/SystemMembersPage';
import { listSearchSchema } from '../../features/list/listSearch';

/** The System members of System (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/system/admin/members')({
  validateSearch: listSearchSchema,
  component: SystemMembersPage,
});
