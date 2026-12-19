import { createFileRoute } from '@tanstack/react-router';
import { ClientKeysPage } from '../../features/clientKeys/ClientKeysPage';

/** System › Sign-in keys (GU-143): the keys the API signs in to Keycloak with. */
export const Route = createFileRoute('/system/admin/sign-in-keys')({
  component: ClientKeysPage,
});
