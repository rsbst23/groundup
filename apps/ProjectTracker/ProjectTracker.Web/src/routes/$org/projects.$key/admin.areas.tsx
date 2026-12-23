import { createFileRoute } from '@tanstack/react-router';
import { AreasPage } from '../../../features/areas/AreasPage';

/** A project's areas and who can see their issues (GU-40), at `/{slug}/projects/{KEY}/admin/areas`. */
export const Route = createFileRoute('/$org/projects/$key/admin/areas')({
  component: function ProjectAreas() {
    const { organization, project } = Route.useRouteContext();
    return <AreasPage project={project} organization={organization} />;
  },
});
