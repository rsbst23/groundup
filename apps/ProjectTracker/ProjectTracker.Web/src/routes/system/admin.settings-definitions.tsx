import { createFileRoute } from '@tanstack/react-router';
import { SettingsAdminPage } from '../../features/settings/admin/SettingsAdminPage';
import { settingsAdminSearchSchema } from '../../features/settings/admin/settingsAdminSearch';

/** The setting definitions (System Admins) of System (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/system/admin/settings-definitions')({
  validateSearch: settingsAdminSearchSchema,
  component: SettingsAdminPage,
});
