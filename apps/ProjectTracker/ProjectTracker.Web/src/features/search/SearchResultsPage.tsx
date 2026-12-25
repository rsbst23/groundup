import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { IssueDto } from '../../api/issues';
import type { ResolvedScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { issueColumns } from '../issues/issueColumns';
import { issuePageHref } from '../issues/issueKeys';
import type { ListSearch } from '../list/listSearch';
import { ListTable, type ListColumn } from '../list/ListTable';
import { useListView, usePageBack } from '../list/useListView';
import { issueResultsQueryOptions } from './searchQueries';

/** What the page says. Kept in one place, ready for localization. */
const TEXT = {
  title: 'Search results',
  emptyText: 'Type something to search.',
  matching: (text: string) => `Issues matching "${text}", from every project you can open.`,
  searchLabel: 'Search title or key',
  loadError: 'Could not search the issues',
};

/** The issue lists' columns, with the project's name: the same as For you's, without the date and flag columns. */
const columns: ListColumn<IssueDto>[] = [
  issueColumns.key,
  issueColumns.project,
  issueColumns.type,
  issueColumns.title,
  issueColumns.status,
  issueColumns.priority,
  issueColumns.updated,
];

interface SearchResultsPageProps {
  organization: ResolvedScopeDto;
  search: ListSearch;
  /** Writes the search params to the address; `replace` while typing in the search box. */
  go: (search: ListSearch, replace: boolean) => void;
}

/**
 * The Search results page (GU-169, Requirement 7): where quick search's View all, and Enter with no row to open, go
 * outside a project. The issues the text in the address (`?q=`) finds in every project the person may open, in the shared
 * list table with its paging and sorting. A row opens the issue's page.
 */
export function SearchResultsPage({ organization, search, go }: SearchResultsPageProps) {
  const router = useRouter();
  const view = useListView(search, go);
  const text = view.state.q?.trim() ?? '';
  const results = useQuery(issueResultsQueryOptions(organization.scope.scopeId, view.state));
  usePageBack(results.data, results.isPlaceholderData, view);
  const open = (issue: IssueDto) => {
    const href = issuePageHref([organization.scope, ...organization.chain], issue.key);
    if (href) {
      void router.navigate({ href });
    }
  };

  return (
    <Paper sx={{ p: 3, overflowX: 'auto' }} aria-label={TEXT.title} component="section">
      <Typography variant="h5" component="h1">
        {TEXT.title}
      </Typography>
      {text !== '' && (
        <Typography variant="body2" color="text.secondary" sx={{ mb: 1 }}>
          {TEXT.matching(text)}
        </Typography>
      )}
      {results.isError ? (
        <ErrorPanel error={results.error} title={TEXT.loadError} />
      ) : (
        <ListTable
          columns={columns}
          rows={text === '' ? [] : results.data?.items}
          rowKey={(issue) => issue.key}
          totalRecords={results.data?.totalRecords ?? 0}
          state={view.state}
          onChange={view.change}
          searchLabel={TEXT.searchLabel}
          pageSize={results.data?.pageSize}
          emptyText={TEXT.emptyText}
          onRowClick={open}
        />
      )}
    </Paper>
  );
}
