import { createFileRoute, redirect } from '@tanstack/react-router';

/** `/system` opens System's members (GU-117). */
export const Route = createFileRoute('/system/')({
  beforeLoad: () => {
    throw redirect({ to: '/system/admin/members', replace: true });
  },
});
