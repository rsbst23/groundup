import { createFileRoute } from '@tanstack/react-router';
import { listSearchSchema } from '../../features/list/listSearch';
import { SystemMembersPage } from '../../features/systemMembers/SystemMembersPage';

// The list's view (page, sort, search) is in the URL (GU-98)
export const Route = createFileRoute('/s/$scope/system-members')({
  validateSearch: listSearchSchema,
  component: SystemMembersPage,
});
