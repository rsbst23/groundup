import { Plus } from 'lucide-react';
import ListItemText from '@mui/material/ListItemText';
import Menu from '@mui/material/Menu';
import MenuItem from '@mui/material/MenuItem';
import { useState } from 'react';
import type { TenantMemberDto, TenantRoleDto } from '../../api/types';
import { PermissionButton } from '../access/PermissionButton';
import { PermissionKeys } from '../access/permissions';
import { rolesToAdd } from './membersQuery';
import { iconSize } from '../../theme/tokens';

interface AddRoleMenuProps {
  member: TenantMemberDto;
  /** The tenant's roles; undefined while loading or when they cannot be read. */
  roles: TenantRoleDto[] | undefined;
  /** Why the roles are missing, when they could not be loaded. */
  rolesUnavailable: string | null;
  busy: boolean;
  /** The current scope's level: only roles given at this level are offered (GU-105). */
  levelKey?: string | null;
  onAdd: (role: TenantRoleDto) => void;
}

/** "Add role": a menu of the roles given at this scope that the member does not hold yet. */
export function AddRoleMenu({ member, roles, rolesUnavailable, busy, levelKey, onAdd }: AddRoleMenuProps) {
  const [anchor, setAnchor] = useState<HTMLElement | null>(null);
  const choices = roles ? rolesToAdd(roles, member, levelKey) : [];

  return (
    <>
      <PermissionButton
        permission={PermissionKeys.RolesAssign}
        size="small"
        variant="outlined"
        startIcon={<Plus size={iconSize.inline} />}
        disabled={busy}
        onClick={(event) => setAnchor(event.currentTarget)}
      >
        Add role
      </PermissionButton>
      <Menu anchorEl={anchor} open={anchor !== null} onClose={() => setAnchor(null)}>
        {rolesUnavailable && (
          <MenuItem disabled>
            <ListItemText primary="Roles unavailable" secondary={rolesUnavailable} />
          </MenuItem>
        )}
        {!rolesUnavailable && roles === undefined && <MenuItem disabled>Loading roles…</MenuItem>}
        {!rolesUnavailable && roles !== undefined && choices.length === 0 && (
          <MenuItem disabled>No other role can be given here</MenuItem>
        )}
        {choices.map((role) => (
          <MenuItem
            key={role.id}
            onClick={() => {
              setAnchor(null);
              onAdd(role);
            }}
          >
            <ListItemText primary={role.name} secondary={role.description ?? undefined} />
          </MenuItem>
        ))}
      </Menu>
    </>
  );
}
