import Badge from '@mui/material/Badge';
import Box from '@mui/material/Box';
import Drawer from '@mui/material/Drawer';
import IconButton from '@mui/material/IconButton';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import Typography from '@mui/material/Typography';
import { useRouter } from '@tanstack/react-router';
import { Wrench, X } from 'lucide-react';
import { useState, type MouseEvent } from 'react';
import { RequestLog } from '../../components/RequestLog';
import { useInspectorEntries } from '../../components/useInspectorEntries';
import { SessionDetails } from '../session/components/SessionDetails';
import { iconSize } from '../../theme/tokens';
import { handlePlainClick } from '../scopes/scopeHref';
import { developerItems } from './shellLinks';

/**
 * The developer tools (GU-165, design §7): a top bar button with the recorded requests' count, opening a side panel
 * with the request log, the session's details (GU-166) and the development pages (Setup, Diagnostics, Mailbox). Loaded only by the dev server
 * (`TopBar` imports it lazily under `import.meta.env.DEV`), so a production build has none of it.
 */
export default function DeveloperPanel() {
  const router = useRouter();
  const [open, setOpen] = useState(false);
  const [tab, setTab] = useState<'requests' | 'session'>('requests');
  const count = useInspectorEntries().length;
  const pages = developerItems(true);

  return (
    <>
      <IconButton aria-label="Developer tools" onClick={() => setOpen(true)}>
        <Badge badgeContent={count} color="primary" max={99}>
          <Wrench size={iconSize.toolbar} />
        </Badge>
      </IconButton>
      <Drawer
        anchor="right"
        open={open}
        onClose={() => setOpen(false)}
        // Over the top bar (which sits above the sidebar's drawer), so the panel's own header and Close are not covered
        sx={{ zIndex: (theme) => theme.zIndex.modal }}
        slotProps={{ paper: { sx: { width: { xs: '100%', sm: 640 }, display: 'flex', flexDirection: 'column' }, role: 'dialog', 'aria-label': 'Developer tools' } }}
      >
        <Box sx={{ display: 'flex', alignItems: 'center', px: 2, pt: 1.5 }}>
          <Typography variant="h6" component="h2" sx={{ flexGrow: 1 }}>
            Developer tools
          </Typography>
          <IconButton aria-label="Close developer tools" onClick={() => setOpen(false)}>
            <X size={iconSize.toolbar} />
          </IconButton>
        </Box>
        <Tabs
          value={tab}
          onChange={(_event, value: string) => (value === 'requests' || value === 'session') && setTab(value)}
          aria-label="Developer tools"
          sx={{ px: 2, borderBottom: 1, borderColor: 'divider' }}
        >
          <Tab value="requests" label="Requests" />
          <Tab value="session" label="Session" />
          {pages.map((page) => (
            <Tab
              key={page.label}
              value={page.href ?? page.label}
              label={page.label}
              component="a"
              href={page.href ?? undefined}
              onClick={(event: MouseEvent<HTMLElement>) =>
                handlePlainClick(event, () => {
                  setOpen(false);
                  void router.navigate({ href: page.href ?? '/' });
                })
              }
            />
          ))}
        </Tabs>
        <Box sx={{ px: 2, display: 'flex', flexDirection: 'column', minHeight: 0, flexGrow: 1 }}>
          {tab === 'requests' ? <RequestLog /> : <SessionDetails />}
        </Box>
      </Drawer>
    </>
  );
}
