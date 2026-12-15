import { createFileRoute } from '@tanstack/react-router';
import { Placeholder } from '../../components/Placeholder';

/** Starred (GU-117): the projects and issues the person starred; a placeholder until its story. */
export const Route = createFileRoute('/$org/starred')({
  component: () => <Placeholder title="Starred" story="later" description="The projects and issues you starred." />,
});