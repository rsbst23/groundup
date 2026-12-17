import MoreHorizIcon from '@mui/icons-material/MoreHoriz';
import Button from '@mui/material/Button';
import Menu from '@mui/material/Menu';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useEffect, useState } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { implicitRoleParent } from '../scopeAccess/scopeAccessQuery';
import { useSession } from '../session/sessionQuery';
import { recordRecentProject } from './recentProjects';
import { ShellMenuItem } from './ShellMenuItem';
import { projectItems } from './shellLinks';

interface ProjectHeaderProps {
  project: ResolvedScopeDto;
}

/**
 * The top of every project page (GU-117, D6): the project's name and key, and its actions menu with
 * Project settings, enabled by the person's permissions in the project.
 */
export function ProjectHeader({ project }: ProjectHeaderProps) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  // The tab is in the project, so the session's permissions are the project's
  const { me } = useSession();
  const inProject = me?.scope?.scopeId === project.scope.scopeId;
  const items = projectItems(project.scope, project.chain, inProject ? me : null, inProject && implicitRoleParent(me?.scope) !== null);
  const close = () => setAnchor(null);
  // Opening a project puts it first in the person's recent projects (GU-113)
  const organizationId = project.chain.find((s) => s.levelKey === 'tenant')?.scopeId;
  useEffect(() => {
    if (me?.userId && organizationId && project.scope.key) {
      recordRecentProject(me.userId, organizationId, { key: project.scope.key, name: project.scope.name });
    }
  }, [me?.userId, organizationId, project.scope.key, project.scope.name]);

  return (
    <Stack direction="row" spacing={2} sx={{ alignItems: 'center', mb: 2 }}>
      <Typography variant="h5" component="h1">
        {project.scope.name}
      </Typography>
      <Typography variant="body2" color="text.secondary" aria-label="Project key">
        {project.scope.key}
      </Typography>
      <Button size="small" startIcon={<MoreHorizIcon />} onClick={(event) => setAnchor(event.currentTarget)}>
        Project settings
      </Button>
      <Menu anchorEl={anchor} open={anchor !== null} onClose={close} slotProps={{ list: { 'aria-label': 'Project settings', dense: true } }}>
        {items.map((item) => (
          <ShellMenuItem key={item.label} item={item} onClose={close} />
        ))}
      </Menu>
    </Stack>
  );
}
