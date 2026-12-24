import { Plus } from 'lucide-react';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import { useQuery } from '@tanstack/react-query';
import { useState } from 'react';
import type { SettingGroupDto } from '../../../api/types';
import { ErrorPanel } from '../../../components/ErrorPanel';
import { ConfirmDialog } from '../../common/ConfirmDialog';
import type { ListState } from '../../list/listSearch';
import { ListTable, type ListColumn } from '../../list/ListTable';
import { usePageBack } from '../../list/useListView';
import { GroupDialog } from './GroupDialog';
import { groupsPageQueryOptions, useSettingsAdminActions } from './settingsAdminQuery';
import { iconSize } from '../../../theme/tokens';

interface GroupsTabProps {
  view: ListState;
  change: (view: ListState, options?: { replace?: boolean }) => void;
}

/** The settings groups, with create, edit and delete (GU-91, requirement 6). */
export function GroupsTab({ view, change }: GroupsTabProps) {
  const groups = useQuery(groupsPageQueryOptions(view));
  const actions = useSettingsAdminActions();
  const [editing, setEditing] = useState<SettingGroupDto | 'new' | null>(null);
  const [deleting, setDeleting] = useState<SettingGroupDto | null>(null);
  usePageBack(groups.data, groups.isPlaceholderData, { state: view, change });

  const open = (group: SettingGroupDto | 'new') => {
    actions.saveGroup.reset();
    setEditing(group);
  };
  const columns: ListColumn<SettingGroupDto>[] = [
    {
      label: 'Name',
      sortField: 'name',
      render: (g) => (
        <Stack>
          <Typography variant="body2">{g.displayName}</Typography>
          <Typography variant="caption" color="text.secondary">
            {g.key}
          </Typography>
        </Stack>
      ),
    },
    { label: 'Description', render: (g) => g.description ?? '' },
    { label: 'Order', sortField: 'displayOrder', render: (g) => g.displayOrder },
    {
      label: 'Actions',
      align: 'right',
      render: (g) => (
        <Stack direction="row" spacing={1} sx={{ justifyContent: 'flex-end' }}>
          <Button size="small" onClick={() => open(g)}>
            Edit
          </Button>
          <Button
            size="small"
            color="error"
            onClick={() => {
              actions.deleteGroup.reset();
              setDeleting(g);
            }}
          >
            Delete
          </Button>
        </Stack>
      ),
    },
  ];

  return (
    <Box>
      <Stack direction="row" sx={{ my: 2 }}>
        <Button variant="contained" startIcon={<Plus size={iconSize.inline} />} onClick={() => open('new')}>
          New group
        </Button>
      </Stack>
      {actions.deleteGroup.isError && <ErrorPanel error={actions.deleteGroup.error} title="Could not delete the group" />}
      {groups.isError ? (
        <ErrorPanel error={groups.error} title="Could not load the groups" />
      ) : (
        <ListTable
          columns={columns}
          rows={groups.data?.items}
          rowKey={(g) => g.id}
          totalRecords={groups.data?.totalRecords ?? 0}
          state={view}
          onChange={change}
          searchLabel="Search name or key"
          emptyText="No groups."
        />
      )}
      {editing !== null && (
        <GroupDialog
          key={editing === 'new' ? 'new' : editing.id}
          group={editing === 'new' ? undefined : editing}
          busy={actions.saveGroup.isPending}
          error={actions.saveGroup.error}
          onClose={() => setEditing(null)}
          onSubmit={(request) =>
            actions.saveGroup.mutate({ id: editing === 'new' ? undefined : editing.id, request }, { onSuccess: () => setEditing(null) })
          }
        />
      )}
      <ConfirmDialog
        open={deleting !== null}
        title="Delete group"
        confirmLabel="Delete"
        destructive
        busy={actions.deleteGroup.isPending}
        onClose={() => setDeleting(null)}
        onConfirm={() => deleting && actions.deleteGroup.mutate(deleting.id, { onSettled: () => setDeleting(null) })}
      >
        Delete the group <strong>{deleting?.displayName}</strong>? Its settings stay, in no group.
      </ConfirmDialog>
    </Box>
  );
}
