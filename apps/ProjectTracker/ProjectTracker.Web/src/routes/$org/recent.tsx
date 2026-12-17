import { createFileRoute } from '@tanstack/react-router';
import { Placeholder } from '../../components/Placeholder';

/** Recent (GU-117): the projects and issues the person opened lately; a placeholder until its story. */
export const Route = createFileRoute('/$org/recent')({
  component: () => <Placeholder title="Recent" story="GU-92" description="The projects and issues you opened lately, with the issues themselves." />,
});