import { createFileRoute } from '@tanstack/react-router';
import { listSearchSchema } from '../../features/list/listSearch';
import { SearchResultsPage } from '../../features/search/SearchResultsPage';

/** Search results (GU-169): the issues the text in `?q=` finds across the organization's projects; reached from quick search. */
export const Route = createFileRoute('/$org/search')({
  validateSearch: listSearchSchema,
  component: function Search() {
    const { organization } = Route.useRouteContext();
    const search = Route.useSearch();
    const navigate = Route.useNavigate();
    return <SearchResultsPage organization={organization} search={search} go={(next, replace) => void navigate({ search: next, replace })} />;
  },
});
