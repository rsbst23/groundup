import AddIcon from '@mui/icons-material/Add';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import MenuItem from '@mui/material/MenuItem';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import type { DefinitionsListView } from '../../../api/settingsAdmin';
import type { SettingDefinitionDto } from '../../../api/types';
import { ErrorPanel } from '../../../components/ErrorPanel';
import { RouterLink } from '../../../components/RouterLink';
import { ConfirmDialog } from '../../common/ConfirmDialog';
import { ListTable, type ListColumn } from '../../list/ListTable';
import { usePageBack } from '../../list/useListView';
import { useScopeLevels } from '../../scopes/useScopeLevels';
import { settingGroupsQueryOptions } from '../settingsQuery';
import { DATA_TYPES } from './definitionForm';
import { DefinitionDialog } from './DefinitionDialog';
import { definitionsPageQueryOptions, useSettingsAdminActions } from './settingsAdminQuery';

interface DefinitionsTabProps {
  view: DefinitionsListView;
  change: (view: DefinitionsListView, options?: { replace?: boolean }) => void;
}

/** Every setting definition, hidden ones too, with create, edit and delete (GU-91, requirement 6). */
export function DefinitionsTab({ view, change }: DefinitionsTabProps) {
  const definitions = useQuery(definitionsPageQueryOptions(view));
  const groups = useQuery(settingGroupsQueryOptions);
  const levels = useScopeLevels();
  const actions = useSettingsAdminActions();
  const [editing, setEditing] = useState<SettingDefinitionDto | 'new' | null>(null);
  const [deleting, setDeleting] = useState<SettingDefinitionDto | null>(null);
  usePageBack(definitions.data, definitions.isPlaceholderData, { state: view, change: (state, options) => change({ ...view, ...state }, options) });

  const open = (definition: SettingDefinitionDto | 'new') => {
    actions.saveDefinition.reset();
    setEditing(definition);
  };
  const groupName = (id: string | null) => groups.data?.find((g) => g.id === id)?.displayName ?? '';
  const levelNames = (ids: string[]) =>
    levels
      .filter((l) => ids.includes(l.id))
      .map((l) => l.name)
      .join(', ') || 'none';

  const columns: ListColumn<SettingDefinitionDto>[] = [
    {
      label: 'Name',
      sortField: 'name',
      render: (d) => (
        <Stack>
          <RouterLink to="/s/$scope/settings/$key" from="/s/$scope/settings/admin" params={(prev) => ({ ...prev, key: d.key })}>
            {d.displayName}
          </RouterLink>
          <Typography variant="caption" color="text.secondary">
            {d.key}
          </Typography>
        </Stack>
      ),
    },
    { label: 'Type', sortField: 'dataType', render: (d) => DATA_TYPES.find((t) => t.value === d.dataType)?.label ?? String(d.dataType) },
    { label: 'Group', sortField: 'group', render: (d) => groupName(d.groupId) },
    { label: 'Levels', render: (d) => levelNames(d.allowedLevelIds) },
    {
      label: '',
      render: (d) => (
        <Stack direction="row" spacing={0.5} useFlexGap sx={{ flexWrap: 'wrap' }}>
          {!d.isVisible && <Chip size="small" label="hidden" />}
          {d.isReadOnly && <Chip size="small" label="read-only" />}
          {d.isSecret && <Chip size="small" label="secret" />}
          {d.isRequired && <Chip size="small" label="required" />}
        </Stack>
      ),
    },
    {
      label: 'Actions',
      align: 'right',
      render: (d) => (
        <Stack direction="row" spacing={1} sx={{ justifyContent: 'flex-end' }}>
          <Button size="small" onClick={() => open(d)}>
            Edit
          </Button>
          <Button size="small" color="error" onClick={() => {
              actions.deleteDefinition.reset();
              setDeleting(d);
            }}>
            Delete
          </Button>
        </Stack>
      ),
    },
  ];

  return (
    <Box>
      <Stack direction="row" sx={{ my: 2 }}>
        <Button variant="contained" startIcon={<AddIcon />} onClick={() => open('new')}>
          New setting
        </Button>
      </Stack>
      {actions.deleteDefinition.isError && <ErrorPanel error={actions.deleteDefinition.error} title="Could not delete the setting" />}
      {definitions.isError ? (
        <ErrorPanel error={definitions.error} title="Could not load the settings" />
      ) : (
        <ListTable
          columns={columns}
          rows={definitions.data?.items}
          rowKey={(d) => d.id}
          totalRecords={definitions.data?.totalRecords ?? 0}
          state={view}
          onChange={(state, options) => change({ ...view, ...state }, options)}
          searchLabel="Search name or key"
          filters={
            <>
              <TextField
                select
                size="small"
                label="Group"
                value={view.group ?? ''}
                onChange={(event) => change({ ...view, group: event.target.value || undefined, page: 1 })}
                sx={{ minWidth: 180 }}
              >
                <MenuItem value="">All</MenuItem>
                {(groups.data ?? []).map((g) => (
                  <MenuItem key={g.id} value={g.key}>
                    {g.displayName}
                  </MenuItem>
                ))}
              </TextField>
              <TextField
                select
                size="small"
                label="Type"
                value={view.dataType ?? ''}
                onChange={(event) => change({ ...view, dataType: event.target.value === '' ? undefined : Number(event.target.value), page: 1 })}
                sx={{ minWidth: 160 }}
              >
                <MenuItem value="">All</MenuItem>
                {DATA_TYPES.map((t) => (
                  <MenuItem key={t.value} value={t.value}>
                    {t.label}
                  </MenuItem>
                ))}
              </TextField>
            </>
          }
          emptyText="No settings."
        />
      )}
      {editing !== null && (
        <DefinitionDialog
          key={editing === 'new' ? 'new' : editing.id}
          definition={editing === 'new' ? undefined : editing}
          groups={groups.data ?? []}
          levels={levels}
          busy={actions.saveDefinition.isPending}
          error={actions.saveDefinition.error}
          onClose={() => setEditing(null)}
          onSubmit={(request) =>
            actions.saveDefinition.mutate(
              { id: editing === 'new' ? undefined : editing.id, request },
              { onSuccess: () => setEditing(null) },
            )
          }
        />
      )}
      <ConfirmDialog
        open={deleting !== null}
        title="Delete setting"
        confirmLabel="Delete"
        destructive
        busy={actions.deleteDefinition.isPending}
        onClose={() => setDeleting(null)}
        onConfirm={() => deleting && actions.deleteDefinition.mutate(deleting.id, { onSettled: () => setDeleting(null) })}
      >
        Delete <strong>{deleting?.displayName}</strong> (<code>{deleting?.key}</code>)? Its values at every scope are deleted too. Code that
        still reads it gets nothing.
      </ConfirmDialog>
    </Box>
  );
}
