import { createFileRoute, redirect } from '@tanstack/react-router';

/** `/{slug}` opens the organization's For you page (GU-117, D15). */
export const Route = createFileRoute('/$org/')({
  beforeLoad: ({ params }) => {
    throw redirect({ to: '/$org/for-you', params, replace: true });
  },
});