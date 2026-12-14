import { createFileRoute } from '@tanstack/react-router';
import { AccessPage } from '../../features/scopeAccess/AccessPage';

// Who can open the scope without being a member (GU-116)
export const Route = createFileRoute('/s/$scope/access')({
  component: AccessPage,
});
