import { createFileRoute } from '@tanstack/react-router';
import { RecentPage } from '../../features/recent/RecentPage';

/** Recent (GU-117, GU-122): the projects and issues the person opened lately in this browser, as Jira's. */
export const Route = createFileRoute('/$org/recent')({
  component: function Recent() {
    const { organization } = Route.useRouteContext();
    return <RecentPage organization={organization} />;
  },
});