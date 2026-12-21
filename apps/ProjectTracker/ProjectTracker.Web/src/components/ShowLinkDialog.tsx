import Alert from '@mui/material/Alert';
import Button from '@mui/material/Button';
import Dialog from '@mui/material/Dialog';
import DialogActions from '@mui/material/DialogActions';
import DialogContent from '@mui/material/DialogContent';
import DialogTitle from '@mui/material/DialogTitle';
import Stack from '@mui/material/Stack';
import { CopyLinkField } from './CopyLinkField';

interface ShowLinkDialogProps {
  /** The link; null closes the dialog. */
  url: string | null;
  /** The dialog's title, e.g. "Join link". */
  title: string;
  /** Why it is shown only now and what it lets someone do. */
  warning: string;
  onClose: () => void;
}

/**
 * Shows a new link once (a join link, or an invitation's after Resend), with Copy link: only its hash is stored, so it
 * cannot be shown again.
 */
export function ShowLinkDialog({ url, title, warning, onClose }: ShowLinkDialogProps) {
  return (
    <Dialog open={url !== null} onClose={onClose} fullWidth maxWidth="md">
      <DialogTitle>{title}</DialogTitle>
      <DialogContent>
        <Stack spacing={2} sx={{ mt: 1 }}>
          <Alert severity="warning">{warning}</Alert>
          {url !== null && <CopyLinkField url={url} label="Link" />}
        </Stack>
      </DialogContent>
      <DialogActions>
        <Button variant="contained" onClick={onClose}>
          Done
        </Button>
      </DialogActions>
    </Dialog>
  );
}
