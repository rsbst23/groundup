import Box from '@mui/material/Box';
import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import type { ReactNode } from 'react';

/**
 * The small centered page for what happens outside the app's work (GU-167, design 4): the product's name and a card,
 * with no top bar and no sidebar, in both color schemes. The sign-in page uses it; the invitation and join pages will.
 */
export function CenteredPage({ children }: { children: ReactNode }) {
  return (
    <Box
      component="main"
      sx={{ minHeight: '100vh', display: 'flex', flexDirection: 'column', alignItems: 'center', justifyContent: 'center', px: 2, py: 4 }}
    >
      <Typography component="p" variant="h5" sx={{ fontWeight: 600, mb: 3 }}>
        Project Tracker
      </Typography>
      <Paper variant="outlined" sx={{ p: { xs: 3, sm: 4 }, width: '100%', maxWidth: 440 }}>
        {children}
      </Paper>
    </Box>
  );
}
