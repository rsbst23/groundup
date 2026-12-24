import AppBar from '@mui/material/AppBar';
import Box from '@mui/material/Box';
import Drawer from '@mui/material/Drawer';
import Toolbar from '@mui/material/Toolbar';
import { useState, type ReactNode } from 'react';
import { TenantPickerDialog } from '../../components/TenantPickerDialog';
import { CreateIssueDialog } from '../issues/CreateIssueDialog';
import { ProjectHeader } from './ProjectHeader';
import { Sidebar } from './Sidebar';
import { TopBar } from './TopBar';
import { SIDEBAR_WIDTH, useSidebarState } from './useSidebarState';
import { useShellScopes } from './useShellScopes';

/**
 * The app shell (GU-117, D6; GU-165), as Jira's: the top bar (TopBar), a sidebar for work in an organization, and a
 * project's header on its pages. Administration is only in the gear and Project settings. The sidebar is permanent
 * (expanded, or collapsed to icons) on wide and narrow screens, and a drawer over the page on a phone (design §2).
 */
export function ShellLayout({ children }: { children: ReactNode }) {
  const [creating, setCreating] = useState(false);
  const { organization, project } = useShellScopes();
  const hasSidebar = organization !== null;
  const sidebar = useSidebarState(hasSidebar);
  const width = sidebar.collapsed ? SIDEBAR_WIDTH.collapsed : SIDEBAR_WIDTH.expanded;
  const paper = {
    boxSizing: 'border-box',
    bgcolor: 'background.sidebar',
    borderRight: 1,
    borderColor: 'divider',
    overflowX: 'hidden',
  } as const;

  return (
    <Box sx={{ display: 'flex' }}>
      <AppBar position="fixed" sx={{ zIndex: (theme) => theme.zIndex.drawer + 1 }}>
        <TopBar
          onCreate={() => setCreating(true)}
          sidebar={hasSidebar ? { mode: sidebar.mode, collapsed: sidebar.collapsed, drawerOpen: sidebar.drawerOpen, onToggle: sidebar.toggle } : null}
        />
      </AppBar>
      {organization &&
        (sidebar.mode === 'phone' ? (
          <Drawer
            variant="temporary"
            open={sidebar.drawerOpen}
            onClose={sidebar.closeDrawer}
            slotProps={{ paper: { sx: { ...paper, width: SIDEBAR_WIDTH.expanded } } }}
          >
            <Toolbar />
            <Sidebar organization={organization} collapsed={false} onNavigate={sidebar.closeDrawer} />
          </Drawer>
        ) : (
          <Drawer
            variant="permanent"
            sx={(theme) => ({
              width,
              flexShrink: 0,
              transition: theme.transitions.create('width', { duration: 150 }),
              '& .MuiDrawer-paper': { ...paper, width, transition: theme.transitions.create('width', { duration: 150 }) },
            })}
          >
            <Toolbar />
            <Sidebar organization={organization} collapsed={sidebar.collapsed} />
          </Drawer>
        ))}
      <Box component="main" sx={{ flexGrow: 1, p: 3, minWidth: 0 }}>
        <Toolbar />
        {project && organization && <ProjectHeader project={project} organization={organization} />}
        {children}
      </Box>
      <TenantPickerDialog />
      {creating && organization && (
        <CreateIssueDialog organization={organization} projectId={project?.scope.scopeId ?? null} onClose={() => setCreating(false)} />
      )}
    </Box>
  );
}
