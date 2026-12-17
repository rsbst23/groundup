import Button, { type ButtonProps } from '@mui/material/Button';
import Tooltip from '@mui/material/Tooltip';
import { useState } from 'react';
import type { ResolvedScopeDto } from '../../api/types';
import { missingPermissionText, ProjectPermissionKeys } from '../access/permissions';
import { CreateProjectDialog } from './CreateProjectDialog';
import { useCanCreateProject } from './useCanCreateProject';

/** "Create project": opens the dialog; disabled with the missing key as its tooltip without `projects.projects.create`. */
export function CreateProjectButton({ organization, label = 'Create project', ...props }: { organization: ResolvedScopeDto; label?: string } & Omit<ButtonProps, 'onClick'>) {
  const allowed = useCanCreateProject(organization);
  const [open, setOpen] = useState(false);
  return (
    <>
      {allowed ? (
        <Button {...props} onClick={() => setOpen(true)}>
          {label}
        </Button>
      ) : (
        <Tooltip title={missingPermissionText(ProjectPermissionKeys.ProjectsCreate)}>
          {/* A disabled button fires no events, so the tooltip needs a wrapper */}
          <span>
            <Button {...props} disabled>
              {label}
            </Button>
          </span>
        </Tooltip>
      )}
      {open && <CreateProjectDialog organization={organization} onClose={() => setOpen(false)} />}
    </>
  );
}
