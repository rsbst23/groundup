import { createFileRoute } from '@tanstack/react-router';
import { Placeholder } from '../../components/Placeholder';

/** System administration's home (GU-117); its pages move here in task 8. */
export const Route = createFileRoute('/system/')({
  component: SystemPage,
});

function SystemPage() {
  return (
    <Placeholder
      title="System administration"
      story="GU-117"
      description="System members, roles, policies, settings, setting definitions and organizations."
    />
  );
}