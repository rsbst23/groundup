import { createFileRoute } from '@tanstack/react-router';
import { IssuesPage } from '../../../features/issues/IssuesPage';
import { issueListSearchSchema } from '../../../features/issues/issueSearch';

/** A project's issues (GU-92): `/{slug}/projects/{KEY}/issues`, with the list's view and the open issue in the address. */
export const Route = createFileRoute('/$org/projects/$key/issues')({
  validateSearch: issueListSearchSchema,
  component: function ProjectIssues() {
    const { organization, project } = Route.useRouteContext();
    const search = Route.useSearch();
    const navigate = Route.useNavigate();
    return (
      <IssuesPage
        project={project}
        organization={organization}
        search={search}
        go={(next, replace) => void navigate({ search: next, replace })}
      />
    );
  },
});
