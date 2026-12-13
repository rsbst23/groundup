import { createFileRoute } from '@tanstack/react-router';
import { SettingsPage } from '../../features/settings/SettingsPage';
import { settingsSearchSchema } from '../../features/settings/settingsSearch';

// The list's view (page, sort, search, group) is in the URL (GU-98)
export const Route = createFileRoute('/s/$scope/settings/')({
  validateSearch: settingsSearchSchema,
  component: SettingsPage,
});