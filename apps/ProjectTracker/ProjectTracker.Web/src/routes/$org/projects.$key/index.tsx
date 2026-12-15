import { createFileRoute, redirect } from '@tanstack/react-router';

/** A project's address alone opens its issues (GU-117). */
export const Route = createFileRoute('/$org/projects/$key/')({
  beforeLoad: ({ params }) => {
    throw redirect({ to: '/$org/projects/$key/issues', params, replace: true });
  },
});