import { createFileRoute } from '@tanstack/react-router';
import { listSearchSchema } from '../../features/list/listSearch';
import { ProjectsPage } from '../../features/shell/ProjectsPage';

/** `/{slug}/projects` (GU-117): the projects the person can open; `?q=` starts the search (GU-169's View all projects). */
export const Route = createFileRoute('/$org/projects/')({
  validateSearch: listSearchSchema.pick({ q: true }),
  component: function OrganizationProjects() {
    const { organization } = Route.useRouteContext();
    const { q } = Route.useSearch();
    // The key makes a new text from quick search start a new search on this page
    return <ProjectsPage key={q ?? ''} organization={organization} initialSearch={q ?? ''} />;
  },
});