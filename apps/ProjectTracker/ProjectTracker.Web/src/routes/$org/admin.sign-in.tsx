import { createFileRoute } from '@tanstack/react-router';
import { OrganizationSignInPage } from '../../features/enterprise/OrganizationSignInPage';

/** An enterprise organization's sign-in (GU-69 part 2): who may join, and the company's sign-in. */
export const Route = createFileRoute('/$org/admin/sign-in')({
  component: OrganizationSignInPage,
});
