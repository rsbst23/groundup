import { createFileRoute } from '@tanstack/react-router';
import { ProjectDetailsPage } from '../../../features/shell/ProjectDetailsPage';

/** A project's own settings (GU-113): details, access, people and delete, at `/{slug}/projects/{KEY}/admin/project`. */
export const Route = createFileRoute('/$org/projects/$key/admin/project')({
  component: function ProjectSettings() {
    const { organization, project } = Route.useRouteContext();
    return <ProjectDetailsPage project={project} organization={organization} />;
  },
});
