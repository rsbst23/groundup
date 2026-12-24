import { Ellipsis } from 'lucide-react';
import Button from '@mui/material/Button';
import Divider from '@mui/material/Divider';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import Tooltip from '@mui/material/Tooltip';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useEffect, useState } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { implicitRoleParent } from '../scopeAccess/scopeAccessQuery';
import { useSession } from '../session/sessionQuery';
import { recordRecentProject } from './recentProjects';
import { ProjectPermissionKeys, missingPermissionText } from '../access/permissions';
import { DeleteProjectDialog } from './DeleteProjectDialog';
import { ShellMenuItem } from './ShellMenuItem';
import { useProjectCan } from './useProjectCan';
import { projectItems } from './shellLinks';
import { iconSize } from '../../theme/tokens';

interface ProjectHeaderProps {
  project: ResolvedScopeDto;
  organization: ResolvedScopeDto;
}

/**
 * The top of every project page (GU-117, D6): the project's name and key, and its actions menu with
 * Project settings, enabled by the person's permissions in the project.
 */
export function ProjectHeader({ project, organization }: ProjectHeaderProps) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const [deleting, setDeleting] = useState(false);
  const canDelete = useProjectCan(project, organization, ProjectPermissionKeys.ProjectsDelete);
  // The tab is in the project, so the session's permissions are the project's
  const { me } = useSession();
  const inProject = me?.scope?.scopeId === project.scope.scopeId;
  const items = projectItems(project.scope, project.chain, inProject ? me : null, inProject && implicitRoleParent(me?.scope) !== null);
  const close = () => setAnchor(null);
  // Opening a project puts it first in the person's recent projects (GU-113)
  const organizationId = project.chain.find((s) => s.levelKey === 'tenant')?.scopeId;
  useEffect(() => {
    if (me?.userId && organizationId && project.scope.key) {
      recordRecentProject(me.userId, organizationId, { id: project.scope.scopeId, key: project.scope.key, name: project.scope.name });
    }
  }, [me?.userId, organizationId, project.scope.scopeId, project.scope.key, project.scope.name]);

  return (
    <Stack direction="row" spacing={2} sx={{ alignItems: 'center', mb: 2 }}>
      <Typography variant="h5" component="h1">
        {project.scope.name}
      </Typography>
      <Typography variant="body2" color="text.secondary" aria-label="Project key">
        {project.scope.key}
      </Typography>
      <Button size="small" startIcon={<Ellipsis size={iconSize.inline} />} onClick={(event) => setAnchor(event.currentTarget)}>
        Project settings
      </Button>
      <Menu anchorEl={anchor} open={anchor !== null} onClose={close} slotProps={{ list: { 'aria-label': 'Project settings', dense: true } }}>
        {items.map((item) => (
          <ShellMenuItem key={item.label} item={item} onClose={close} />
        ))}
        <Divider />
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
      {deleting && (
        <DeleteProjectDialog
          project={{ id: project.scope.scopeId, name: project.scope.name, key: project.scope.key ?? '' }}
          organization={organization}
          onClose={() => setDeleting(false)}
        />
      )}
    </Stack>
  );
}
