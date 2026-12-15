import { createFileRoute } from '@tanstack/react-router';
import { ProjectsPage } from '../../features/shell/ProjectsPage';

/** `/{slug}/projects` (GU-117): the projects the person can open. */
export const Route = createFileRoute('/$org/projects/')({
  component: function OrganizationProjects() {
    const { organization } = Route.useRouteContext();
    return <ProjectsPage organization={organization} />;
  },
});