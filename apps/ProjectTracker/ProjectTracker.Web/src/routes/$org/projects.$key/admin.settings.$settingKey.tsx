import { createFileRoute } from '@tanstack/react-router';
import { SettingPage } from '../../../features/settings/SettingPage';
import { settingSearchSchema } from '../../../features/settings/settingsSearch';

/** A setting of a project (GU-117): the same page under every scope's administration. */
export const Route = createFileRoute('/$org/projects/$key/admin/settings/$settingKey')({
  validateSearch: settingSearchSchema,
  component: SettingRoute,
});

function SettingRoute() {
  const { settingKey } = Route.useParams();
  return <SettingPage settingKey={settingKey} />;
}
