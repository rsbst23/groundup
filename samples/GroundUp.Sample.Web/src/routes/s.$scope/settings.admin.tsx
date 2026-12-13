import { createFileRoute } from '@tanstack/react-router';
import { SettingsAdminPage } from '../../features/settings/admin/SettingsAdminPage';
import { settingsAdminSearchSchema } from '../../features/settings/admin/settingsAdminSearch';

// The tab and its list view are in the URL (GU-91); the path wins over a setting with the key "admin"
export const Route = createFileRoute('/s/$scope/settings/admin')({
  validateSearch: settingsAdminSearchSchema,
  component: SettingsAdminPage,
});
