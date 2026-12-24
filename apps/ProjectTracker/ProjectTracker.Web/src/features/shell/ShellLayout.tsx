import AppBar from '@mui/material/AppBar';
import Box from '@mui/material/Box';
import Drawer from '@mui/material/Drawer';
import Toolbar from '@mui/material/Toolbar';
import { useState, type ReactNode } from 'react';
import { RequestInspector } from '../../components/RequestInspector';
import { TenantPickerDialog } from '../../components/TenantPickerDialog';
import { useInspectorEntries } from '../../components/useInspectorEntries';
import { CreateIssueDialog } from '../issues/CreateIssueDialog';
import { ProjectHeader } from './ProjectHeader';
import { Sidebar } from './Sidebar';
import { TopBar } from './TopBar';
import { useShellScopes } from './useShellScopes';

const drawerWidth = 240;

/**
 * The app shell (GU-117, D6; GU-165), as Jira's: the top bar (TopBar), a sidebar for work in an organization, and a
 * project's header on its pages. Administration is only in the gear and Project settings.
 */
export function ShellLayout({ children }: { children: ReactNode }) {
  const [inspectorOpen, setInspectorOpen] = useState(false);
  const [creating, setCreating] = useState(false);
  const requestCount = useInspectorEntries().length;
  const { organization, project } = useShellScopes();

  return (
    <Box sx={{ display: 'flex' }}>
      <AppBar position="fixed" sx={{ zIndex: (theme) => theme.zIndex.drawer + 1 }}>
        <TopBar onCreate={() => setCreating(true)} requestCount={requestCount} onOpenRequests={() => setInspectorOpen(true)} />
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
