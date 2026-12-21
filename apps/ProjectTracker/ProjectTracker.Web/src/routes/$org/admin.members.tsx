import { createFileRoute } from '@tanstack/react-router';
import { MembersPage } from '../../features/members/MembersPage';
import { listSearchSchemaFor } from '../../features/list/listSearch';
import { memberFilters } from '../../features/members/memberFilters';

/** The members of an organization (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/admin/members')({
  validateSearch: listSearchSchemaFor(memberFilters),
  component: MembersPage,
});
