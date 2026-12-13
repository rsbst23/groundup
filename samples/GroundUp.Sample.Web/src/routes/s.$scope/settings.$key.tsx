import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import { createFileRoute } from '@tanstack/react-router';

// GU-91 task 6 builds the setting's page (the tree); a stub so the list can link to it
export const Route = createFileRoute('/s/$scope/settings/$key')({
  component: SettingPage,
});

function SettingPage() {
  const { key } = Route.useParams();
  return (
    <Paper sx={{ p: 3 }}>
      <Typography variant="h5">{key}</Typography>
      <Typography color="text.secondary">The setting's page comes with GU-91 task 6.</Typography>
    </Paper>
  );
}