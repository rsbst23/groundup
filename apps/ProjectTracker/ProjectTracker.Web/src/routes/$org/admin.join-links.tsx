import { createFileRoute } from '@tanstack/react-router';
import { JoinLinksPage } from '../../features/joinLinks/JoinLinksPage';
import { joinLinkFilters } from '../../features/joinLinks/joinLinkFilters';
import { listSearchSchemaFor } from '../../features/list/listSearch';

/** The join links of an organization (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/admin/join-links')({
  validateSearch: listSearchSchemaFor(joinLinkFilters),
  component: JoinLinksPage,
});
