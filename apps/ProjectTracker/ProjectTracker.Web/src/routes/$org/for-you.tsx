import { createFileRoute } from '@tanstack/react-router';
import { Placeholder } from '../../components/Placeholder';

/** For you (GU-117): the organization's home, a placeholder until issues exist (GU-92). */
export const Route = createFileRoute('/$org/for-you')({
  component: ForYouPage,
});

function ForYouPage() {
  return (
    <Placeholder
      title="For you"
      story="GU-92"
      description="The issues assigned to you and the ones you worked on recently, across the projects you can open."
    />
  );
}