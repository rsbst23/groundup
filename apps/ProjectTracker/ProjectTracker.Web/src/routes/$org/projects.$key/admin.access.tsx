import { createFileRoute } from '@tanstack/react-router';
import { AccessPage } from '../../../features/scopeAccess/AccessPage';

/** Who can open the scope (GU-116) of a project (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/projects/$key/admin/access')({
  component: AccessPage,
});
