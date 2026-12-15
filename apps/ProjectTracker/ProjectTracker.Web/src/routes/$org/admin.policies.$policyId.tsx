import { createFileRoute } from '@tanstack/react-router';
import { PolicyEditorPage } from '../../features/policies/PolicyEditorPage';
import { policyEditorSearchSchema } from '../../features/policies/policySearch';

/** A policy of an organization (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/admin/policies/$policyId')({
  validateSearch: policyEditorSearchSchema,
  component: PolicyEditorPage,
});
