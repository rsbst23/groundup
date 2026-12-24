import { X } from 'lucide-react';
import Box from '@mui/material/Box';
import Chip from '@mui/material/Chip';
import Divider from '@mui/material/Divider';
import Drawer from '@mui/material/Drawer';
import IconButton from '@mui/material/IconButton';
import Stack from '@mui/material/Stack';
import Toolbar from '@mui/material/Toolbar';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { MembershipStatus, membershipStatusLabel } from '../../api/labels';
import type { MemberRoleDto, TenantMemberDto, TenantRoleDto } from '../../api/types';
import { PermissionButton } from '../access/PermissionButton';
import { missingPermissionText, PermissionKeys } from '../access/permissions';
import { AddRoleMenu } from './AddRoleMenu';
import { memberName, roleChipLabel } from './membersQuery';
import { iconSize } from '../../theme/tokens';

/** The panel's width; the page leaves room for it. */
export const MEMBER_PANEL_WIDTH = 380;

interface MemberPanelProps {
  /** The member shown; null closes the panel. */
  member: TenantMemberDto | null;
  scopeName: string;
  isYou: boolean;
  roles: TenantRoleDto[] | undefined;
  rolesUnavailable: string | null;
  levelKey: string | null;
  canAssign: boolean;
  busy: boolean;
  onAddRole: (role: TenantRoleDto) => void;
  onRemoveRole: (role: MemberRoleDto) => void;
  onPermissions: () => void;
  onRemove: () => void;
  onClose: () => void;
}

/**
 * One member's details at the current scope (GU-105 task 13, mockup 3): who they are, their roles
 * here (remove one, add one), a link to their effective permissions, and removing them.
 */
export function MemberPanel(props: MemberPanelProps) {
  const { member, scopeName, isYou, roles, rolesUnavailable, levelKey, canAssign, busy } = props;
  return (
    <Drawer
      anchor="right"
      variant="persistent"
      open={member !== null}
      sx={{ [`& .MuiDrawer-paper`]: { width: MEMBER_PANEL_WIDTH, boxSizing: 'border-box' } }}
    >
      <Toolbar />
      {member && (
        <Box sx={{ p: 2.5 }} aria-label={`Details of ${memberName(member)}`}>
          <Stack direction="row" sx={{ alignItems: 'flex-start' }}>
            <Box sx={{ flexGrow: 1, minWidth: 0 }}>
              <Typography variant="h6" noWrap>
                {memberName(member)}
                {isYou && ' (you)'}
              </Typography>
              <Typography variant="body2" color="text.secondary" noWrap>
                {member.email}
              </Typography>
            </Box>
            <IconButton aria-label="Close the details" onClick={props.onClose}>
              <X size={iconSize.toolbar} />
            </IconButton>
          </Stack>
          <Stack direction="row" spacing={1} sx={{ mt: 2, alignItems: 'center' }}>
            <Typography variant="body2" color="text.secondary" sx={{ width: 70 }}>
              Status
            </Typography>
            <Chip
              size="small"
              variant="outlined"
              color={member.status === MembershipStatus.Pending ? 'warning' : 'success'}
              label={membershipStatusLabel(member.status)}
            />
          </Stack>

          <Divider sx={{ my: 2 }} />
          <Typography variant="subtitle2" gutterBottom>
            Roles here
          </Typography>
          <Stack direction="row" spacing={1} useFlexGap sx={{ flexWrap: 'wrap', mb: 1.5 }}>
            {member.roles.length === 0 && (
              <Typography variant="body2" color="text.secondary">
                No roles in {scopeName}.
              </Typography>
            )}
            {member.roles.map((role) => (
              <Tooltip key={role.roleId} title={canAssign ? '' : missingPermissionText(PermissionKeys.RolesAssign)}>
                <Chip
                  label={roleChipLabel(role)}
                  disabled={busy}
                  onDelete={canAssign ? () => props.onRemoveRole(role) : undefined}
                />
              </Tooltip>
            ))}
          </Stack>
          <AddRoleMenu
            member={member}
            roles={roles}
            rolesUnavailable={rolesUnavailable}
            levelKey={levelKey}
            busy={busy}
            onAdd={props.onAddRole}
          />
          <Typography variant="caption" component="div" color="text.secondary" sx={{ mt: 1 }}>
            Offers only roles that can be given in {scopeName}.
          </Typography>

          <Divider sx={{ my: 2 }} />
          <Typography variant="subtitle2" gutterBottom>
            Permissions
          </Typography>
          <PermissionButton permission={PermissionKeys.PermissionsRead} size="small" onClick={props.onPermissions}>
            View effective permissions →
          </PermissionButton>

          <Divider sx={{ my: 2 }} />
          <PermissionButton
            permission={PermissionKeys.MembersDelete}
            variant="outlined"
            color="error"
            disabled={busy}
            onClick={props.onRemove}
          >
            Remove from {scopeName}
          </PermissionButton>
          <Typography variant="caption" component="div" color="text.secondary" sx={{ mt: 1 }}>
            Their roles here go. Memberships below follow each level's rule: they stay while the person is still a
            member above.
          </Typography>
        </Box>
      )}
    </Drawer>
  );
}
