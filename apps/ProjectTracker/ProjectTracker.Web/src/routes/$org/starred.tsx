import { createFileRoute } from '@tanstack/react-router';
import { StarredPage } from '../../features/stars/StarredPage';

/** Starred (GU-117, GU-122): the projects the person starred, oldest first, as Jira's. */
export const Route = createFileRoute('/$org/starred')({
  component: function Starred() {
    const { organization } = Route.useRouteContext();
    return <StarredPage organization={organization} />;
  },
});