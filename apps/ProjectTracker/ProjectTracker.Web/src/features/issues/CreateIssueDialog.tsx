import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useRouter } from '@tanstack/react-router';
import { useState } from 'react';
import { fieldErrorsFor } from '../../api/errors';
import { createIssue, IssuePriority, IssueType, type ScopePersonDto } from '../../api/issues';
import type { ResolvedScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { missingPermissionText, ProjectPermissionKeys } from '../access/permissions';
import { useSession } from '../session/sessionQuery';
import { projectsPageQueryOptions } from '../shell/projectsQuery';
import { useRecentProjects } from '../shell/recentProjects';
import { useCanInProject } from '../shell/useProjectCan';
import { AreaPicker } from '../areas/AreaPicker';
import { AssigneePicker } from './AssigneePicker';
import { defaultProjectId, DESCRIPTION_MAX, TITLE_MAX } from './issueForm';
import { issueInListHref } from './issueKeys';
import { issuePriorityOptions, issueTypeOptions } from './issueLabels';
import { issuesKey } from './issuesQuery';

const FIELDS = ['title', 'type', 'priority', 'areaId', 'assigneeId', 'description'] as const;

/** The dialog lists this many of the person's projects, by name. */
const PROJECTS_SHOWN = 100;

interface CreateIssueDialogProps {
  organization: ResolvedScopeDto;
  /** The project to start on (a project's list, or the project the tab is in); null for the most recent one. */
  projectId: string | null;
  onClose: () => void;
}

/**
 * Creates an issue (GU-92, D13, R6.5), as Jira's dialog: the project (among those the person may open; Create is
 * disabled, with the reason, in one where they may not create issues), title, type, priority, area (GU-40), assignee and
 * description; the rest is set later. After creating, the project's list opens with the new issue beside it.
 * Mounted only while open, so each opening starts empty.
 */
export function CreateIssueDialog({ organization, projectId: preset, onClose }: CreateIssueDialogProps) {
  const router = useRouter();
  const queryClient = useQueryClient();
  const { me } = useSession();
  const organizationId = organization.scope.scopeId;
  const projects = useQuery(projectsPageQueryOptions(organizationId, 1, PROJECTS_SHOWN, ''));
  const recent = useRecentProjects(me?.userId, organizationId);
  const [chosen, setChosen] = useState<string | null>(null);
  const [title, setTitle] = useState('');
  const [type, setType] = useState<number>(IssueType.Task);
  const [priority, setPriority] = useState<number>(IssuePriority.Medium);
  const [areaId, setAreaId] = useState<string | null>(null);
  const [assignee, setAssignee] = useState<ScopePersonDto | null>(null);
  const [description, setDescription] = useState('');
  const list = projects.data?.items ?? [];
  const projectId = chosen ?? defaultProjectId(list, preset, recent);
  const project = list.find((p) => p.id === projectId) ?? null;
  const allowed = useCanInProject(projectId, organization, ProjectPermissionKeys.IssuesCreate);
  const create = useMutation({
    mutationFn: () =>
      createIssue(projectId!, {
        title: title.trim(),
        type: type as IssueType,
        priority: priority as IssuePriority,
        areaId,
        assigneeId: assignee?.userId ?? null,
        description: description.trim() || null,
      }),
    onSuccess: async (issue) => {
      await queryClient.invalidateQueries({ queryKey: issuesKey });
      onClose();
      const href = project?.key ? issueInListHref(project.key, [organization.scope, ...organization.chain], issue.key) : null;
      if (href) {
        await router.navigate({ href });
      }
    },
  });
  const { byField } = fieldErrorsFor(create.error, FIELDS);
  const ready = project !== null && allowed === true && title.trim() !== '';
  const edit = () => create.reset();
  return (
    <Dialog open onClose={create.isPending ? undefined : onClose} fullWidth maxWidth="sm" aria-labelledby="create-issue-title">
      <form
        onSubmit={(event) => {
          event.preventDefault();
          if (ready) {
            create.mutate();
          }
        }}
      >
        <DialogTitle id="create-issue-title">Create issue</DialogTitle>
        <DialogContent>
          <Stack spacing={2} sx={{ mt: 1 }}>
            {projects.isError && <ErrorPanel error={projects.error} title="Could not load your projects" />}
            {projects.isSuccess && list.length === 0 && <Alert severity="info">There is no project you can open in {organization.scope.name} yet.</Alert>}
            <TextField
              select
              label="Project"
              size="small"
              value={projectId ?? ''}
              disabled={!projects.isSuccess || list.length === 0}
              onChange={(event) => {
                edit();
                setChosen(event.target.value);
                // The areas and people of another project are others
                setAreaId(null);
                setAssignee(null);
              }}
              error={allowed === false}
              helperText={allowed === false ? `${missingPermissionText(ProjectPermissionKeys.IssuesCreate)} in this project.` : undefined}
            >
              {list.map((p) => (
                <MenuItem key={p.id} value={p.id}>
                  {p.name} ({p.key})
                </MenuItem>
              ))}
            </TextField>
            <TextField
              label="Title"
              size="small"
              autoFocus
              value={title}
              onChange={(event) => {
                edit();
                setTitle(event.target.value);
              }}
              error={Boolean(byField.title)}
              helperText={byField.title}
              slotProps={{ htmlInput: { maxLength: TITLE_MAX } }}
            />
            <Stack direction="row" spacing={2}>
              <TextField
                select
                label="Type"
                size="small"
                value={String(type)}
                onChange={(event) => {
                  edit();
                  setType(Number(event.target.value));
                }}
                error={Boolean(byField.type)}
                helperText={byField.type}
                sx={{ flex: 1 }}
              >
                {issueTypeOptions.map((option) => (
                  <MenuItem key={option.value} value={String(option.value)}>
                    {option.label}
                  </MenuItem>
                ))}
              </TextField>
              <TextField
                select
                label="Priority"
                size="small"
                value={String(priority)}
                onChange={(event) => {
                  edit();
                  setPriority(Number(event.target.value));
                }}
                error={Boolean(byField.priority)}
                helperText={byField.priority}
                sx={{ flex: 1 }}
              >
                {issuePriorityOptions.map((option) => (
                  <MenuItem key={option.value} value={String(option.value)}>
                    {option.label}
                  </MenuItem>
                ))}
              </TextField>
            </Stack>
            {projectId && (
              <AreaPicker
                key={`area-${projectId}`}
                projectId={projectId}
                value={areaId}
                onChange={(next) => {
                  edit();
                  setAreaId(next);
                }}
                error={byField.areaId}
              />
            )}
            {projectId && (
              <AssigneePicker
                key={projectId}
                projectId={projectId}
                areaId={areaId}
                value={assignee}
                onChange={(person) => {
                  edit();
                  setAssignee(person);
                }}
                error={byField.assigneeId}
              />
            )}
            <TextField
              label="Description (optional)"
              size="small"
              multiline
              minRows={3}
              value={description}
              onChange={(event) => {
                edit();
                setDescription(event.target.value);
              }}
              error={Boolean(byField.description)}
              helperText={byField.description}
              slotProps={{ htmlInput: { maxLength: DESCRIPTION_MAX } }}
            />
            {create.isError && <ErrorPanel error={create.error} title="Could not create the issue" placedFields={FIELDS} />}
          </Stack>
        </DialogContent>
        <DialogActions>
          <Button onClick={onClose} disabled={create.isPending}>
            Cancel
          </Button>
          <Button type="submit" variant="contained" disabled={!ready} loading={create.isPending}>
            Create
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}
