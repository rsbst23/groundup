import Box from '@mui/material/Box';
import Breadcrumbs from '@mui/material/Breadcrumbs';
import Divider from '@mui/material/Divider';
import IconButton from '@mui/material/IconButton';
import Link from '@mui/material/Link';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import Tab from '@mui/material/Tab';
import Tabs from '@mui/material/Tabs';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useRouter, useRouterState } from '@tanstack/react-router';
import { ChevronRight, Ellipsis } from 'lucide-react';
import { useEffect, useState, type MouseEvent } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { canonicalPathname, PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import { iconSize } from '../../theme/tokens';
import { missingPermissionText, ProjectPermissionKeys } from '../access/permissions';
import { handlePlainClick } from '../scopes/scopeHref';
import { useSession } from '../session/sessionQuery';
import { DeleteProjectDialog } from './DeleteProjectDialog';
import { scopeInitial } from './identity';
import { recordRecentProject } from '../recent/recentStore';
import { StarButton } from '../stars/StarButton';
import { ScopeAvatar } from './ScopeAvatar';
import { useProjectCan } from './useProjectCan';

interface ProjectHeaderProps {
  project: ResolvedScopeDto;
  organization: ResolvedScopeDto;
}

/**
 * The top of every project page (GU-117, D6; GU-165 design §9), as Jira's: a breadcrumb (Projects › the project), the
 * project's avatar, name and key, its ••• (Project actions: Project settings for those who may change the project, as
 * the sidebar's ••• (D11), and Delete project; GU-166 design §7), and tabs for its views (Issues). The star beside the name (GU-122).
 */
export function ProjectHeader({ project, organization }: ProjectHeaderProps) {
  const router = useRouter();
  const pathname = useRouterState({ select: (s) => canonicalPathname(s.location.pathname) });
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const [deleting, setDeleting] = useState(false);
  const canDelete = useProjectCan(project, organization, ProjectPermissionKeys.ProjectsDelete);
  const canChange = useProjectCan(project, organization, ProjectPermissionKeys.ProjectsUpdate);
  const { me } = useSession();
  const close = () => setAnchor(null);
  // Opening a project puts it first in the person's recent projects (GU-113)
  const organizationId = project.chain.find((s) => s.levelKey === 'tenant')?.scopeId;
  useEffect(() => {
    if (me?.userId && organizationId && project.scope.key) {
      recordRecentProject(me.userId, organizationId, { id: project.scope.scopeId, key: project.scope.key, name: project.scope.name });
    }
  }, [me?.userId, organizationId, project.scope.scopeId, project.scope.key, project.scope.name]);

  const allProjects = scopeHref(organization.scope, organization.chain, 'projects');
  const issues = scopeHref({ levelKey: PROJECT_LEVEL, key: project.scope.key }, [organization.scope, ...organization.chain], 'issues');
  // Project settings opens on Details, which everyone who may change the project may open (design §7)
  const settings = scopeHref({ levelKey: PROJECT_LEVEL, key: project.scope.key }, [organization.scope, ...organization.chain], 'admin/project');
  const issuesPath = issues ? router.buildLocation({ to: issues }).pathname : null;
  // The Issues view is its list and an issue's own page (/{slug}/browse/WEB-12); the settings pages are no view
  const onIssues = (issuesPath !== null && pathname === issuesPath) || pathname.split('/').includes('browse');
  const go = (href: string | null) => (event: MouseEvent<HTMLElement>) => {
    if (href) {
      handlePlainClick(event, () => void router.navigate({ href }));
    }
  };

  return (
    <Box sx={{ mb: 2, borderBottom: 1, borderColor: 'divider' }}>
      <Breadcrumbs aria-label="Breadcrumb" separator={<ChevronRight size={iconSize.inline} />} sx={{ typography: 'body2', mb: 0.5 }}>
        <Link href={allProjects ? router.buildLocation({ to: allProjects }).publicHref : undefined} color="text.secondary" onClick={go(allProjects)}>
          Projects
        </Link>
        <Typography variant="body2" color="text.primary" aria-current="page">
          {project.scope.name}
        </Typography>
      </Breadcrumbs>
      <Stack direction="row" spacing={1.5} sx={{ alignItems: 'center' }}>
        <ScopeAvatar id={project.scope.scopeId} letters={scopeInitial(project.scope.name)} size={28} />
        <Typography variant="h5" component="h1">
          {project.scope.name}
        </Typography>
        <Typography variant="body2" color="text.secondary" aria-label="Project key">
          {project.scope.key}
        </Typography>
        {/* GU-122: the star beside the name, as Jira's */}
        <StarButton
          organizationId={organization.scope.scopeId}
          project={{ projectId: project.scope.scopeId, key: project.scope.key ?? '', name: project.scope.name }}
        />
        <Tooltip title="Project actions">
          <IconButton size="small" aria-label="Project actions" onClick={(event) => setAnchor(event.currentTarget)}>
            <Ellipsis size={iconSize.inline} />
          </IconButton>
        </Tooltip>
      </Stack>
      <Menu anchorEl={anchor} open={anchor !== null} onClose={close} slotProps={{ list: { 'aria-label': 'Project actions', dense: true } }}>
        {canChange && settings && (
          <MenuItem
            dense
            component="a"
            href={router.buildLocation({ to: settings }).publicHref}
            onClick={(event: MouseEvent<HTMLElement>) => {
              close();
              go(settings)(event);
            }}
          >
            Project settings
          </MenuItem>
        )}
        {canChange && settings && <Divider />}
        {canDelete ? (
          <MenuItem
            dense
            onClick={() => {
              close();
              setDeleting(true);
            }}
          >
            Delete project…
          </MenuItem>
        ) : (
          <Tooltip title={missingPermissionText(ProjectPermissionKeys.ProjectsDelete)} placement="left">
            <span>
              <MenuItem disabled dense>
                Delete project…
              </MenuItem>
            </span>
          </Tooltip>
        )}
      </Menu>
      <Tabs value={onIssues ? 'issues' : false} aria-label="Project views" sx={{ mt: 1, minHeight: 40 }}>
        <Tab
          value="issues"
          label="Issues"
          component="a"
          href={issues ? router.buildLocation({ to: issues }).publicHref : undefined}
          onClick={go(issues)}
        />
      </Tabs>
      {deleting && (
        <DeleteProjectDialog
          project={{ id: project.scope.scopeId, name: project.scope.name, key: project.scope.key ?? '' }}
          organization={organization}
          onClose={() => setDeleting(false)}
        />
      )}
    </Box>
  );
}
