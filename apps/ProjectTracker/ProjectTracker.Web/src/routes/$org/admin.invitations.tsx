import { createFileRoute } from '@tanstack/react-router';
import { InvitationsPage } from '../../features/invitations/InvitationsPage';
import { invitationFilters } from '../../features/invitations/invitationFilters';
import { listSearchSchemaFor } from '../../features/list/listSearch';

/** The invitations of an organization (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/admin/invitations')({
  validateSearch: listSearchSchemaFor(invitationFilters),
  component: InvitationsPage,
});
