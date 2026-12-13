import { createFileRoute } from '@tanstack/react-router';
import { settingSearchSchema } from '../../features/settings/settingsSearch';
import { SettingPage } from '../../features/settings/SettingPage';

export const Route = createFileRoute('/s/$scope/settings/$key')({
  validateSearch: settingSearchSchema,
  component: SettingRoute,
});

function SettingRoute() {
  const { key } = Route.useParams();
  return <SettingPage settingKey={key} />;
}