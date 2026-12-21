import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import type { IssueDto } from '../../api/issues';
import type { ResolvedScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { issueColumns } from '../issues/issueColumns';
import { issuePageHref } from '../issues/issueKeys';
import { myIssuesQueryOptions } from '../issues/issuesQuery';
import { myIssueFilters } from '../issues/myIssueFilters';
import type { ListSearch } from '../list/listSearch';
import { ListTable, type ListColumn } from '../list/ListTable';
import { useListView, usePageBack } from '../list/useListView';
import { useSession } from '../session/sessionQuery';
import { FirstProjectCard } from '../shell/FirstProjectCard';
import { projectsPageQueryOptions } from '../shell/projectsQuery';

/** For you's columns: the issue lists' own, with Project and without Assignee (always the viewer). */
const columns: ListColumn<IssueDto>[] = [
  issueColumns.key,
  issueColumns.project,
  issueColumns.type,
  issueColumns.title,
  issueColumns.status,
  issueColumns.priority,
  issueColumns.due,
  issueColumns.flagged,
  issueColumns.updated,
];

interface ForYouPageProps {
  organization: ResolvedScopeDto;
  search: ListSearch;
  /** Writes the search params to the address; `replace` while typing in the search box. */
  go: (search: ListSearch, replace: boolean) => void;
}

/**
 * For you (GU-92D), the organization's home: the first-project card for an organization with no projects, else the
 * issues assigned to the viewer in every project they can open, newest update first, sortable, searchable and
 * filtered by column, with the view in the address. A row opens the issue's page.
 */
export function ForYouPage({ organization, search, go }: ForYouPageProps) {
  const router = useRouter();
  const organizationId = organization.scope.scopeId;
  const view = useListView(search, go, myIssueFilters);
  const { me } = useSession();
  // The same query the first-project card reads: with no project there is nothing to be assigned
  const projects = useQuery(projectsPageQueryOptions(organizationId, 1, 1, ''));
  const hasProjects = projects.isSuccess && projects.data.totalRecords > 0;
  const issues = useQuery({ ...myIssuesQueryOptions(organizationId, view.state, me?.userId), enabled: hasProjects && me !== undefined });
  usePageBack(issues.data, issues.isPlaceholderData, view);
  const open = (issue: IssueDto) => {
    const href = issuePageHref([organization.scope, ...organization.chain], issue.key);
    if (href) {
      void router.navigate({ href });
    }
  };

  return (
    <>
      <FirstProjectCard organization={organization} />
      {hasProjects && (
        <Paper sx={{ p: 3, overflowX: 'auto' }} aria-label="Assigned to me" component="section">
          <Typography variant="h6" component="h2">
            Assigned to me
          </Typography>
          {issues.isError ? (
            <ErrorPanel error={issues.error} title="Could not load your issues" />
          ) : (
            <ListTable
              columns={columns}
              rows={issues.data?.items}
              rowKey={(issue) => issue.key}
              totalRecords={issues.data?.totalRecords ?? 0}
              state={view.state}
              onChange={view.change}
              searchLabel="Search title or key"
              columnFilters={myIssueFilters}
              pageSize={issues.data?.pageSize}
              emptyText="No issues are assigned to you."
              onRowClick={open}
            />
          )}
        </Paper>
      )}
    </>
  );
}
