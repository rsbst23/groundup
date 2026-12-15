import { createFileRoute } from '@tanstack/react-router';
import { PolicyEditorPage } from '../../../features/policies/PolicyEditorPage';
import { policyEditorSearchSchema } from '../../../features/policies/policySearch';

/** A policy of a project (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/projects/$key/admin/policies/$policyId')({
  validateSearch: policyEditorSearchSchema,
  component: PolicyEditorPage,
});
