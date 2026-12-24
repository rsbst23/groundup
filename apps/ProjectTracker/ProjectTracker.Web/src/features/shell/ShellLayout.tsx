import AppBar from '@mui/material/AppBar';
import Box from '@mui/material/Box';
import Drawer from '@mui/material/Drawer';
import Toolbar from '@mui/material/Toolbar';
import { useEffect, useState, type ReactNode } from 'react';
import { TenantPickerDialog } from '../../components/TenantPickerDialog';
import { CreateIssueDialog } from '../issues/CreateIssueDialog';
import { scopeHref } from '../../routing/addresses';
import { rememberOrganization } from './lastOrganization';
import { useSession } from '../session/sessionQuery';
import { ProjectHeader } from './ProjectHeader';
import { SettingsMenu } from './SettingsMenu';
import { Sidebar } from './Sidebar';
import { TopBar } from './TopBar';
import { SIDEBAR_WIDTH, useSidebarState } from './useSidebarState';
import { useSettingsArea } from './useSettingsArea';
import { useShellScopes } from './useShellScopes';

/**
 * The app shell (GU-117, D6; GU-165), as Jira's: the top bar (TopBar), a column on the left, and a project's header on
 * its pages. The column is the sidebar for work in an organization, or on a settings page its area's menu (GU-166,
 * design §5), which takes the sidebar's place as Jira's settings pages do. It is permanent (expanded, or collapsed to
 * icons) on wide and narrow screens, and a drawer over the page on a phone; both share the same collapsed state.
 */
export function ShellLayout({ children }: { children: ReactNode }) {
  const [creating, setCreating] = useState(false);
  const { organization, project } = useShellScopes();
  const area = useSettingsArea();
  const { me } = useSession();
  // The area's menu where there is one: an organization's or a project's needs its organization, Personal settings a
  // signed-in person (signed out, the Session page is the sign-in)
  const settings =
    area === 'system' || (area === 'personal' && me)
      ? area
      : organization && (area === 'organization' || (area === 'project' && project))
        ? area
        : null;
  const hasSidebar = organization !== null || settings !== null;
  // Back to your work, from System administration (design §8): the organization this tab was last in
  const forYou = organization ? scopeHref(organization.scope, organization.chain, 'for-you') : null;
  useEffect(() => {
    if (forYou) {
      rememberOrganization(forYou);
    }
  }, [forYou]);
  const sidebar = useSidebarState(hasSidebar);
  const width = sidebar.collapsed ? SIDEBAR_WIDTH.collapsed : SIDEBAR_WIDTH.expanded;
  const paper = {
    boxSizing: 'border-box',
    bgcolor: 'background.sidebar',
    borderRight: 1,
    borderColor: 'divider',
    overflowX: 'hidden',
  } as const;
  const column = (collapsed: boolean, onNavigate?: () => void) =>
    settings ? (
      <SettingsMenu kind={settings} organization={organization} project={project} collapsed={collapsed} onNavigate={onNavigate} />
    ) : organization ? (
      <Sidebar organization={organization} collapsed={collapsed} onNavigate={onNavigate} />
    ) : null;

  return (
    <Box sx={{ display: 'flex' }}>
      <AppBar position="fixed" sx={{ zIndex: (theme) => theme.zIndex.drawer + 1 }}>
        <TopBar
          onCreate={() => setCreating(true)}
          sidebar={hasSidebar ? { mode: sidebar.mode, collapsed: sidebar.collapsed, drawerOpen: sidebar.drawerOpen, onToggle: sidebar.toggle } : null}
        />
      </AppBar>
      {hasSidebar &&
        (sidebar.mode === 'phone' ? (
          <Drawer
            variant="temporary"
            open={sidebar.drawerOpen}
            onClose={sidebar.closeDrawer}
            slotProps={{ paper: { sx: { ...paper, width: SIDEBAR_WIDTH.expanded } } }}
          >
            <Toolbar />
            {column(false, sidebar.closeDrawer)}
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
            {column(sidebar.collapsed)}
          </Drawer>
        ))}
      <Box component="main" sx={{ flexGrow: 1, p: 3, minWidth: 0 }}>
        <Toolbar />
        {project && organization && settings !== 'project' && <ProjectHeader project={project} organization={organization} />}
        {children}
      </Box>
      <TenantPickerDialog />
      {creating && organization && (
        <CreateIssueDialog organization={organization} projectId={project?.scope.scopeId ?? null} onClose={() => setCreating(false)} />
      )}
    </Box>
  );
}
