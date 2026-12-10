import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Link from '@mui/material/Link';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { Fragment } from 'react';
import { openScopePicker } from '../features/scopes/scopePickerRequest';
import { sessionPath } from '../features/scopes/scopeTree';
import { useSession } from '../features/session/sessionQuery';
import { useSessionActions } from '../features/session/useSessionActions';

/**
 * Where the session is, in the top bar (GU-105): the path down to the current scope, each part above
 * it a link that enters that scope, and CHANGE, which opens the scope picker. Hidden while signed out
 * or when the session has no scope.
 */
export function ScopePath() {
  const { me } = useSession();
  const { switchScope } = useSessionActions();
  const scope = me?.scope;
  if (!me || !scope) {
    return null;
  }
  const path = sessionPath(scope);
  return (
    <Box
      sx={{
        display: 'flex',
        alignItems: 'center',
        gap: 1,
        px: 2,
        py: 0.5,
        mr: 2,
        borderRadius: 4,
        border: 1,
        borderColor: 'rgba(255,255,255,0.5)',
        minWidth: 0,
      }}
      aria-label="Current scope"
    >
      {path.map((part, index) => {
        const isCurrent = index === path.length - 1;
        return (
          <Fragment key={`${part.levelKey}:${part.scopeId}`}>
            {index > 0 && (
              <Typography component="span" variant="body2" sx={{ opacity: 0.7 }}>
                ›
              </Typography>
            )}
            {isCurrent ? (
              <Tooltip title={part.levelKey}>
                <Typography component="span" variant="body2" sx={{ fontWeight: 500 }} noWrap>
                  {part.name}
                </Typography>
              </Tooltip>
            ) : (
              <Link
                component="button"
                type="button"
                variant="body2"
                color="inherit"
                underline="always"
                disabled={switchScope.isPending}
                title={`Go to ${part.name}`}
                onClick={() => switchScope.mutate({ levelKey: part.levelKey, scopeId: part.scopeId })}
                sx={{ whiteSpace: 'nowrap' }}
              >
                {part.name}
              </Link>
            )}
          </Fragment>
        );
      })}
      <Button color="inherit" size="small" onClick={openScopePicker} sx={{ ml: 1 }}>
        Change
      </Button>
      {switchScope.isError && (
        <Typography component="span" variant="caption" color="warning.light">
          Could not go there
        </Typography>
      )}
    </Box>
  );
}
