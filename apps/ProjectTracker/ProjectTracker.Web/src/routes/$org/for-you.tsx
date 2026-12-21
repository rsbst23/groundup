import { createFileRoute } from '@tanstack/react-router';
import { ForYouPage } from '../../features/forYou/ForYouPage';
import { myIssueFilters } from '../../features/issues/myIssueFilters';
import { listSearchSchemaFor } from '../../features/list/listSearch';

/** For you (GU-117, GU-92D): the organization's home, the issues assigned to the viewer, with the list's view in the address. */
export const Route = createFileRoute('/$org/for-you')({
  validateSearch: listSearchSchemaFor(myIssueFilters),
  component: function ForYou() {
    const { organization } = Route.useRouteContext();
    const search = Route.useSearch();
    const navigate = Route.useNavigate();
    return <ForYouPage organization={organization} search={search} go={(next, replace) => void navigate({ search: next, replace })} />;
  },
});
