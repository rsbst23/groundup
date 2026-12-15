import { createFileRoute } from '@tanstack/react-router';
import { MemberPermissionsPage } from '../../features/members/MemberPermissionsPage';
import { memberPermissionsSearchSchema } from '../../features/members/memberPermissions';

/** A member's effective permissions of an organization (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/admin/members_/$userId/permissions')({
  validateSearch: memberPermissionsSearchSchema,
  component: MemberPermissionsPage,
});
