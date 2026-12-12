import { createFileRoute } from '@tanstack/react-router';
import { MemberPermissionsPage } from '../../features/members/MemberPermissionsPage';
import { memberPermissionsSearchSchema } from '../../features/members/memberPermissions';

// Not nested under /members (the trailing underscore): its own page, carrying the members list's view
// for the back link and the permissions table's view (GU-103)
export const Route = createFileRoute('/s/$scope/members_/$userId/permissions')({
  validateSearch: memberPermissionsSearchSchema,
  component: MemberPermissionsPage,
});
