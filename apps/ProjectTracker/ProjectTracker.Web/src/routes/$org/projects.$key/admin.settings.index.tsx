import { createFileRoute } from '@tanstack/react-router';
import { SettingsPage } from '../../../features/settings/SettingsPage';
import { settingsSearchSchema } from '../../../features/settings/settingsSearch';

/** The settings of a project (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/projects/$key/admin/settings/')({
  validateSearch: settingsSearchSchema,
  component: SettingsPage,
});
