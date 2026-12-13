import Button, { type ButtonProps } from '@mui/material/Button';
import IconButton, { type IconButtonProps } from '@mui/material/IconButton';
import Tooltip from '@mui/material/Tooltip';
import { missingPermissionText, useCan } from './permissions';

interface PermissionProps {
  /** The permission the action needs. Without it the button is disabled and says which one is missing. */
  permission: string;
  /**
   * Why the action is not possible here even with the permission (for example a role defined above
   * this scope, GU-105). When set, the button is disabled and the tooltip says so.
   */
  blockedReason?: string | null;
}

/** A button that is disabled, with a tooltip naming the permission, when the session lacks it. */
export function PermissionButton({ permission, blockedReason, disabled, ...props }: ButtonProps & PermissionProps) {
  const allowed = useCan(permission);
  if (allowed && !blockedReason) {
    return <Button disabled={disabled} {...props} />;
  }
  return (
    <Tooltip title={blockedReason ?? missingPermissionText(permission)}>
      {/* A disabled button fires no events, so the tooltip needs a wrapper */}
      <span>
        <Button disabled {...props} />
      </span>
    </Tooltip>
  );
}

/** An icon button with the same rule. `label` is the tooltip and accessible name when allowed. */
export function PermissionIconButton({
  permission,
  blockedReason,
  label,
  disabled,
  ...props
}: IconButtonProps & PermissionProps & { label: string }) {
  const allowed = useCan(permission);
  return (
    <Tooltip title={blockedReason ?? (allowed ? label : missingPermissionText(permission))}>
      <span>
        <IconButton aria-label={label} disabled={disabled || !allowed || Boolean(blockedReason)} {...props} />
      </span>
    </Tooltip>
  );
}
