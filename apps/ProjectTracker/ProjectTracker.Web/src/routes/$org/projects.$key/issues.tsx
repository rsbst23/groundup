import { createFileRoute } from '@tanstack/react-router';
import { Placeholder } from '../../../components/Placeholder';

/** A project's issues (GU-117): a placeholder until GU-92. */
export const Route = createFileRoute('/$org/projects/$key/issues')({
  component: IssuesPage,
});

function IssuesPage() {
  return (
    <Placeholder
      title="Issues"
      story="GU-92"
      description="The project's issues: a list with column filters, sorting and paging, and the issue in a side panel."
    />
  );
}