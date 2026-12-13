import ContentCopyIcon from '@mui/icons-material/ContentCopy';
import Alert from '@mui/material/Alert';
import AlertTitle from '@mui/material/AlertTitle';
import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Chip from '@mui/material/Chip';
import IconButton from '@mui/material/IconButton';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { ApiError } from '../api/errors';
import { refusalText } from '../features/access/permissions';
import { useStartSignIn } from '../features/session/useStartSignIn';

interface ErrorPanelProps {
  error: unknown;
  /** Shown above the message, for example "Could not load members". */
  title?: string;
  /** Fields a form shows its own errors under (GU-92): their field errors are not listed again here. */
  placedFields?: readonly string[];
}

/** Shows any error from an API call: status, message, error code, details and the correlation ID. */
export function ErrorPanel({ error, title, placedFields = [] }: ErrorPanelProps) {
  const startSignIn = useStartSignIn();
  const apiError = error instanceof ApiError ? error : null;
  // A permission or role refusal names what is missing (GU-98); the keys are then not listed again
  const refusal = apiError ? refusalText(apiError) : undefined;
  const message = refusal ?? (error instanceof Error ? error.message : String(error));
  const status = apiError ? (apiError.status === 0 ? 'No response' : `HTTP ${apiError.status}`) : null;
  // With field errors (GU-92), list those a form does not show, with their field; otherwise the plain details
  const details = !apiError || refusal
    ? []
    : apiError.fieldErrors.length > 0
      ? apiError.fieldErrors
          .filter((e) => !placedFields.includes(e.field))
          .map((e) => (e.field ? `${e.field}: ${e.message}` : e.message))
      : apiError.errors;

  return (
    <Alert
      severity="error"
      action={
        apiError?.errorCode === 'REAUTH_REQUIRED' ? (
          // Ask for the password (the session is past its absolute lifetime) and come back here
          <Button
            color="inherit"
            size="small"
            loading={startSignIn.isPending}
            onClick={() => startSignIn.mutate({ kind: 'login', forceLogin: true })}
          >
            Sign in again
          </Button>
        ) : undefined
      }
    >
      <AlertTitle>{title ?? status ?? 'Error'}</AlertTitle>
      <Box sx={{ display: 'flex', gap: 1, alignItems: 'center', flexWrap: 'wrap' }}>
        {title && status && <Typography variant="body2">{status}</Typography>}
        {apiError?.errorCode && <Chip size="small" label={apiError.errorCode} />}
        <Typography variant="body2">{message}</Typography>
      </Box>
      {details.length > 0 && (
        <Box component="ul" sx={{ m: 0, mt: 1, pl: 3 }}>
          {details.map((detail) => (
            <li key={detail}>
              <Typography variant="body2">{detail}</Typography>
            </li>
          ))}
        </Box>
      )}
      {apiError?.correlationId && (
        <Box sx={{ display: 'flex', alignItems: 'center', mt: 1 }}>
          <Typography variant="caption" sx={{ fontFamily: 'monospace' }}>
            Correlation ID: {apiError.correlationId}
          </Typography>
          <Tooltip title="Copy">
            <IconButton
              size="small"
              aria-label="Copy correlation ID"
              onClick={() => void navigator.clipboard.writeText(apiError.correlationId ?? '')}
            >
              <ContentCopyIcon fontSize="inherit" />
            </IconButton>
          </Tooltip>
        </Box>
      )}
    </Alert>
  );
}
