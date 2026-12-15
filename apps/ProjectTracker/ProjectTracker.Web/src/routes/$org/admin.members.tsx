import { createFileRoute } from '@tanstack/react-router';
import { MembersPage } from '../../features/members/MembersPage';
import { listSearchSchema } from '../../features/list/listSearch';

/** The members of an organization (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/admin/members')({
  validateSearch: listSearchSchema,
  component: MembersPage,
});
