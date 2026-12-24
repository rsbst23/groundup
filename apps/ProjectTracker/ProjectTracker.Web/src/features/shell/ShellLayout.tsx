import { Plus } from 'lucide-react';
import AppBar from '@mui/material/AppBar';
import Badge from '@mui/material/Badge';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Drawer from '@mui/material/Drawer';
import Link from '@mui/material/Link';
import Toolbar from '@mui/material/Toolbar';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useRouter } from '@tanstack/react-router';
import { useState, type ReactNode } from 'react';
import { scopeHref } from '../../routing/addresses';
import { RequestInspector } from '../../components/RequestInspector';
import { TenantPickerDialog } from '../../components/TenantPickerDialog';
import { useInspectorEntries } from '../../components/useInspectorEntries';
import { CreateIssueDialog } from '../issues/CreateIssueDialog';
import { handlePlainClick } from '../scopes/scopeHref';
import { GearMenu } from './GearMenu';
import { ProfileMenu } from './ProfileMenu';
import { ProjectHeader } from './ProjectHeader';
import { Sidebar } from './Sidebar';
import { useShellScopes } from './useShellScopes';
import { iconSize } from '../../theme/tokens';

const drawerWidth = 240;

/**
 * The app shell (GU-117, D6), as Jira's: a top bar (the logo to For you, Create, the gear, the
 * profile menu, and the Requests panel for testing), a sidebar for work in an organization, and a
 * project's header on its pages. Administration is only in the gear and Project settings.
 */
export function ShellLayout({ children }: { children: ReactNode }) {
  const router = useRouter();
  const [inspectorOpen, setInspectorOpen] = useState(false);
  const [creating, setCreating] = useState(false);
  const requestCount = useInspectorEntries().length;
  const { organization, project, inSystem } = useShellScopes();
  // Where the tab is (GU-117): the organization, and the project inside it
  const where = inSystem ? ['System'] : [organization?.scope.name, project?.scope.name].filter((n): n is string => Boolean(n));
  const home = organization ? (scopeHref(organization.scope, organization.chain, 'for-you') ?? '/') : '/';
  const homeHref = router.buildLocation({ to: home }).publicHref;

  return (
    <Box sx={{ display: 'flex' }}>
      <AppBar position="fixed" sx={{ zIndex: (theme) => theme.zIndex.drawer + 1 }}>
        <Toolbar>
          <Link
            href={homeHref}
            color="inherit"
            underline="none"
            variant="h6"
            sx={{ mr: 3 }}
            onClick={(event) => handlePlainClick(event, () => void router.navigate({ href: home }))}
          >
            Project Tracker
          </Link>
          {organization ? (
            <Button color="inherit" variant="outlined" size="small" startIcon={<Plus size={iconSize.inline} />} onClick={() => setCreating(true)}>
              Create
            </Button>
          ) : (
            <Tooltip title="Issues are created in an organization's projects: open an organization first">
              <span>
                <Button color="inherit" variant="outlined" size="small" startIcon={<Plus size={iconSize.inline} />} disabled sx={{ '&.Mui-disabled': { color: 'inherit', opacity: 0.6 } }}>
                  Create
                </Button>
              </span>
            </Tooltip>
          )}
          {where.length > 0 && (
            <Typography variant="body1" aria-label="Current scope" sx={{ ml: 3 }} noWrap>
              {where.join(' › ')}
            </Typography>
          )}
          <Box sx={{ flexGrow: 1 }} />
          <GearMenu />
          <ProfileMenu />
          <Badge badgeContent={requestCount} color="secondary" max={99} sx={{ ml: 2 }}>
            <Button color="inherit" variant="outlined" size="small" onClick={() => setInspectorOpen(true)}>
              Requests
            </Button>
          </Badge>
        </Toolbar>
      </AppBar>
      {organization && (
        <Drawer
          variant="permanent"
          sx={{ width: drawerWidth, flexShrink: 0, [`& .MuiDrawer-paper`]: { width: drawerWidth, boxSizing: 'border-box' } }}
        >
          <Toolbar />
          <Sidebar organization={organization} />
        </Drawer>
      )}
      <Box component="main" sx={{ flexGrow: 1, p: 3, minWidth: 0 }}>
        <Toolbar />
        {project && organization && <ProjectHeader project={project} organization={organization} />}
        {children}
      </Box>
      <RequestInspector open={inspectorOpen} onClose={() => setInspectorOpen(false)} />
      <TenantPickerDialog />
      {creating && organization && (
        <CreateIssueDialog organization={organization} projectId={project?.scope.scopeId ?? null} onClose={() => setCreating(false)} />
      )}
    </Box>
  );
}
