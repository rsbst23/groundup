import { Flag } from 'lucide-react';
import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Checkbox from '@mui/material/Checkbox';
import FormControlLabel from '@mui/material/FormControlLabel';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useState, type ReactNode } from 'react';
import { ApiError, fieldErrorsFor } from '../../api/errors';
import { deleteIssue, updateIssue, type IssueDto } from '../../api/issues';
import type { ResolvedScopeDto } from '../../api/types';
import { ErrorPanel } from '../../components/ErrorPanel';
import { missingPermissionText, ProjectPermissionKeys } from '../access/permissions';
import { ConfirmDialog } from '../common/ConfirmDialog';
import { formatDateTime } from '../common/dates';
import { IssueHistory } from './IssueHistory';
import { useProjectCan } from '../shell/useProjectCan';
import { AreaPicker } from '../areas/AreaPicker';
import { AssigneePicker } from './AssigneePicker';
import { changesOf, DESCRIPTION_MAX, formOf, isChanged, ISSUE_FIELDS, TITLE_MAX, type IssueForm } from './issueForm';
import { issuePriorityOptions, issueStatusOptions, issueTypeOptions, type IssueOption } from './issueLabels';
import { issueQueryOptions, issuesKey } from './issuesQuery';
import { forgetRecentIssue, recordRecentIssue } from '../recent/recentStore';
import { useSession } from '../session/sessionQuery';
import { iconSize } from '../../theme/tokens';

interface IssueDetailProps {
  /** The issue's key, as in the address. */
  issueKey: string;
  project: ResolvedScopeDto;
  organization: ResolvedScopeDto;
  /** Buttons next to the key, for example Open in full page and Close. */
  actions?: ReactNode;
  /** After the issue was deleted. */
  onDeleted: () => void;
}

/**
 * Records the shown issue as recent (GU-122, Requirement 5.1), from the data the page already has: its id, key, title and
 * project; one that answers 404 (deleted, or no longer open to the person) is forgotten.
 */
function useRecordRecentIssue(issueKey: string, issue: IssueDto | undefined, error: unknown, organizationId: string) {
  const { me } = useSession();
  const userId = me?.userId;
  const gone = error instanceof ApiError && error.status === 404;
  useEffect(() => {
    if (userId && issue) {
      recordRecentIssue(userId, organizationId, { id: issue.id, key: issue.key, title: issue.title, projectName: issue.projectName ?? '' });
    }
    // A new issue, or a change of its key or title, records it again
  }, [userId, organizationId, issue?.id, issue?.key, issue?.title, issue?.projectName]); // eslint-disable-line react-hooks/exhaustive-deps
  useEffect(() => {
    if (userId && gone) {
      forgetRecentIssue(userId, organizationId, { key: issueKey });
    }
  }, [userId, organizationId, gone, issueKey]);
}

/**
 * One issue (GU-92, R6.3): its key and title, the fields as one form with Save and Cancel (D12), who reported it and
 * when it changed (G1), and Delete. Used by the section beside the list and by the full page. Without
 * projects.issues.update the fields are disabled and say why; the API decides.
 */
export function IssueDetail({ issueKey, project, organization, actions, onDeleted }: IssueDetailProps) {
  const issue = useQuery(issueQueryOptions(issueKey));
  useRecordRecentIssue(issueKey, issue.data, issue.error, organization.scope.scopeId);
  if (issue.isError) {
    const gone = issue.error instanceof ApiError && issue.error.status === 404;
    return (
      <Stack spacing={2}>
        <Stack direction="row" sx={{ justifyContent: 'flex-end' }}>
          {actions}
        </Stack>
        {gone ? (
          <Alert severity="warning">{issueKey} does not exist, or you cannot open it.</Alert>
        ) : (
          <ErrorPanel error={issue.error} title={`Could not load ${issueKey}`} />
        )}
      </Stack>
    );
  }
  if (!issue.isSuccess) {
    return <Typography color="text.secondary">Loading {issueKey}…</Typography>;
  }
  // A new answer (after a save, or someone else's change) starts the form again from it
  return (
    <IssueEditor
      key={`${issue.data.key}|${issue.data.updatedAt ?? ''}`}
      issue={issue.data}
      project={project}
      organization={organization}
      actions={actions}
      onDeleted={onDeleted}
    />
  );
}

interface IssueEditorProps extends Omit<IssueDetailProps, 'issueKey'> {
  issue: IssueDto;
}

function IssueEditor({ issue, project, organization, actions, onDeleted }: IssueEditorProps) {
  const queryClient = useQueryClient();
  const canUpdate = useProjectCan(project, organization, ProjectPermissionKeys.IssuesUpdate);
  const canDelete = useProjectCan(project, organization, ProjectPermissionKeys.IssuesDelete);
  const [form, setForm] = useState<IssueForm>(() => formOf(issue));
  const [deleting, setDeleting] = useState(false);
  const save = useMutation({
    mutationFn: () => updateIssue(issue.key, changesOf(form)),
    onSuccess: async (saved) => {
      queryClient.setQueryData(issueQueryOptions(saved.key).queryKey, saved);
      await queryClient.invalidateQueries({ queryKey: issuesKey, predicate: (query) => query.queryKey[2] === 'list' });
    },
  });
  const remove = useMutation({
    mutationFn: () => deleteIssue(issue.key),
    onSuccess: async () => {
      setDeleting(false);
      onDeleted();
      queryClient.removeQueries({ queryKey: issueQueryOptions(issue.key).queryKey });
      await queryClient.invalidateQueries({ queryKey: issuesKey });
    },
  });
  const changed = isChanged(form, issue);
  const { byField } = fieldErrorsFor(save.error, ISSUE_FIELDS);
  const edit = (changes: Partial<IssueForm>) => {
    save.reset();
    setForm((current) => ({ ...current, ...changes }));
  };
  const disabled = !canUpdate || save.isPending;

  const select = (label: string, field: 'type' | 'status' | 'priority', options: IssueOption[]) => (
    <TextField
      select
      size="small"
      label={label}
      value={String(form[field])}
      disabled={disabled}
      onChange={(event) => edit({ [field]: Number(event.target.value) })}
      error={Boolean(byField[field])}
      helperText={byField[field]}
      sx={{ minWidth: 140, flex: 1 }}
    >
      {options.map((option) => (
        <MenuItem key={option.value} value={String(option.value)}>
          {option.label}
        </MenuItem>
      ))}
    </TextField>
  );

  return (
    <Box
      component="form"
      aria-label={`Issue ${issue.key}`}
      onSubmit={(event: React.FormEvent) => {
        event.preventDefault();
        if (changed && form.title.trim() !== '') {
          save.mutate();
        }
      }}
    >
      <Stack spacing={2}>
        <Stack direction="row" spacing={1} sx={{ alignItems: 'center' }}>
          <Typography variant="body2" color="text.secondary" aria-label="Issue key">
            {issue.key}
          </Typography>
          {issue.isFlagged && <Box component="span" role="img" aria-label="Flagged" sx={{ display: 'inline-flex', color: 'error.main' }}><Flag size={iconSize.inline} /></Box>}
          <Box sx={{ flexGrow: 1 }} />
          {actions}
        </Stack>
        {!canUpdate && (
          <Alert severity="info">You can read this issue. {missingPermissionText(ProjectPermissionKeys.IssuesUpdate)} to change it.</Alert>
        )}
        <TextField
          label="Title"
          value={form.title}
          disabled={disabled}
          onChange={(event) => edit({ title: event.target.value })}
          error={Boolean(byField.title) || form.title.trim() === ''}
          helperText={byField.title ?? (form.title.trim() === '' ? 'An issue needs a title.' : undefined)}
          slotProps={{ htmlInput: { maxLength: TITLE_MAX } }}
        />
        <Stack direction="row" spacing={2} useFlexGap sx={{ flexWrap: 'wrap' }}>
          {select('Status', 'status', issueStatusOptions)}
          {select('Priority', 'priority', issuePriorityOptions)}
          {select('Type', 'type', issueTypeOptions)}
        </Stack>
        <AreaPicker
          projectId={issue.projectId}
          value={form.areaId}
          disabled={disabled}
          onChange={(areaId) => edit({ areaId })}
          error={byField.areaId}
        />
        <AssigneePicker
          projectId={issue.projectId}
          areaId={form.areaId}
          value={form.assignee}
          disabled={disabled}
          onChange={(assignee) => edit({ assignee })}
          error={byField.assigneeId}
        />
        <Stack direction="row" spacing={2} useFlexGap sx={{ flexWrap: 'wrap' }}>
          <TextField
            size="small"
            type="number"
            label="Estimate (hours)"
            value={form.estimateHours}
            disabled={disabled}
            onChange={(event) => edit({ estimateHours: event.target.value })}
            error={Boolean(byField.estimateHours)}
            helperText={byField.estimateHours}
            sx={{ flex: 1, minWidth: 120 }}
          />
          <TextField
            size="small"
            type="number"
            label="Story points"
            value={form.storyPoints}
            disabled={disabled}
            onChange={(event) => edit({ storyPoints: event.target.value })}
            error={Boolean(byField.storyPoints)}
            helperText={byField.storyPoints}
            sx={{ flex: 1, minWidth: 120 }}
          />
          <TextField
            size="small"
            type="date"
            label="Due date"
            value={form.dueDate}
            disabled={disabled}
            onChange={(event) => edit({ dueDate: event.target.value })}
            error={Boolean(byField.dueDate)}
            helperText={byField.dueDate}
            slotProps={{ inputLabel: { shrink: true } }}
            sx={{ flex: 1, minWidth: 150 }}
          />
        </Stack>
        <FormControlLabel
          control={<Checkbox checked={form.isFlagged} disabled={disabled} onChange={(event) => edit({ isFlagged: event.target.checked })} />}
          label="Flagged"
        />
        <TextField
          label="Description"
          multiline
          minRows={4}
          value={form.description}
          disabled={disabled}
          onChange={(event) => edit({ description: event.target.value })}
          error={Boolean(byField.description)}
          helperText={byField.description}
          slotProps={{ htmlInput: { maxLength: DESCRIPTION_MAX } }}
        />
        {save.isError && <ErrorPanel error={save.error} title={`Could not save ${issue.key}`} placedFields={ISSUE_FIELDS} />}
        {canUpdate && (
          <Stack direction="row" spacing={1}>
            <Button type="submit" variant="contained" disabled={!changed || form.title.trim() === ''} loading={save.isPending}>
              Save
            </Button>
            <Button
              disabled={!changed || save.isPending}
              onClick={() => {
                save.reset();
                setForm(formOf(issue));
              }}
            >
              Cancel
            </Button>
          </Stack>
        )}
        <Typography variant="body2" color="text.secondary">
          Created by {issue.reporterName} on {formatDateTime(issue.createdAt)}
          {issue.updatedAt && (
            <>
              <br />
              Updated {formatDateTime(issue.updatedAt)}
            </>
          )}
        </Typography>
        <IssueHistory issueKey={issue.key} />
        <Box>
          {canDelete ? (
            <Button color="error" variant="outlined" size="small" onClick={() => setDeleting(true)}>
              Delete issue…
            </Button>
          ) : (
            <Tooltip title={missingPermissionText(ProjectPermissionKeys.IssuesDelete)}>
              <span>
                <Button color="error" variant="outlined" size="small" disabled>
                  Delete issue…
                </Button>
              </span>
            </Tooltip>
          )}
        </Box>
      </Stack>
      <ConfirmDialog
        open={deleting}
        title={`Delete ${issue.key}?`}
        confirmLabel="Delete"
        destructive
        busy={remove.isPending}
        onConfirm={() => remove.mutate()}
        onClose={() => {
          remove.reset();
          setDeleting(false);
        }}
      >
        <Typography>
          {issue.key} “{issue.title}” is removed from the project. Its number is not given to another issue.
        </Typography>
        {remove.isError && (
          <Box sx={{ mt: 2 }}>
            <ErrorPanel error={remove.error} title={`Could not delete ${issue.key}`} />
          </Box>
        )}
      </ConfirmDialog>
    </Box>
  );
}
