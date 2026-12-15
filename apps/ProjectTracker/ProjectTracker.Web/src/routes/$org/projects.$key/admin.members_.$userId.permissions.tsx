import { createFileRoute } from '@tanstack/react-router';
import { MemberPermissionsPage } from '../../../features/members/MemberPermissionsPage';
import { memberPermissionsSearchSchema } from '../../../features/members/memberPermissions';

/** A member's effective permissions of a project (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/projects/$key/admin/members_/$userId/permissions')({
  validateSearch: memberPermissionsSearchSchema,
  component: MemberPermissionsPage,
});
