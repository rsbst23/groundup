import { createFileRoute } from '@tanstack/react-router';
import { ProjectsPage } from '../../features/shell/ProjectsPage';

/** The gear's Organization › Projects (GU-117): every project an admin can see, and New project. */
export const Route = createFileRoute('/$org/admin/projects')({
  component: function AdminProjects() {
    const { organization } = Route.useRouteContext();
    return <ProjectsPage organization={organization} />;
  },
});