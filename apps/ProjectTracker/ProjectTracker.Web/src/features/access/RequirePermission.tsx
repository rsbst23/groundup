import Alert from '@mui/material/Alert';
import AlertTitle from '@mui/material/AlertTitle';
import Paper from '@mui/material/Paper';
import Typography from '@mui/material/Typography';
import type { ReactNode } from 'react';
import { useScopeLevels } from '../scopes/useScopeLevels';
import { useSession } from '../session/sessionQuery';
import { notInheritedText } from './scopeAccessText';
import { can, permissionRequiredText } from './permissions';

interface RequirePermissionProps {
  /** The key the page's list endpoint needs, for example `PermissionKeys.MembersRead`. */
  permission: string;
  /** What the user would do on the page, for the message: "see this page". */
  purpose?: string;
  /** Shown below the message when the permission is missing (for example what the user can still do). */
  fallback?: ReactNode;
  children: ReactNode;
}

/**
 * Shows the page only when the session holds the permission its data needs; otherwise says which
 * permission is missing, without calling the API (GU-98). It also names the role the user has here
 * as a member of the parent (GU-116), or, at a level that does not inherit roles, says why roles held
 * above do not help here (GU-105). Put it inside `RequireTenant`. The API
 * still checks every request; a 403 that arrives anyway is shown by `ErrorPanel`.
 */
export function RequirePermission({ permission, purpose = 'see this page', fallback, children }: RequirePermissionProps) {
  const { me } = useSession();
  const levels = useScopeLevels();
  if (can(me, permission)) {
    return <>{children}</>;
  }
  const why = me?.scope ? notInheritedText(me.scope, levels, [permission]) : null;
  return (
    <Paper sx={{ p: 3 }}>
      <Alert severity="info">
        <AlertTitle>Permission needed</AlertTitle>
        {permissionRequiredText([permission], purpose)}
        {why && (
          <Typography variant="body2" sx={{ mt: 1 }}>
            {why}
          </Typography>
        )}
      </Alert>
      {fallback}
    </Paper>
  );
}
