import { Copy } from 'lucide-react';
import Button from '@mui/material/Button';
import Stack from '@mui/material/Stack';
import TextField from '@mui/material/TextField';
import { useRef, useState } from 'react';
import { copyOrSelect, copyOutcomeText, type CopyOutcome } from './copyLink';
import { iconSize } from '../theme/tokens';

interface CopyLinkFieldProps {
  /** The link, shown read-only. */
  url: string;
  /** The field's label (also its accessible name), e.g. "Link for ana@example.com". */
  label: string;
}

/**
 * A link shown once (an invitation or join link, GU-69 part 3), read-only, with a Copy link button. Only the token's
 * hash is stored, so the page that shows it is the only place it can be copied.
 */
export function CopyLinkField({ url, label }: CopyLinkFieldProps) {
  const field = useRef<HTMLInputElement>(null);
  const [outcome, setOutcome] = useState<CopyOutcome | null>(null);

  return (
    <Stack direction="row" spacing={1} sx={{ alignItems: 'flex-start' }}>
      <TextField
        inputRef={field}
        label={label}
        value={url}
        size="small"
        fullWidth
        helperText={copyOutcomeText(outcome)}
        slotProps={{ htmlInput: { readOnly: true, onFocus: (event: React.FocusEvent<HTMLInputElement>) => event.target.select() } }}
      />
      <Button
        startIcon={<Copy size={iconSize.inline} />}
        sx={{ flexShrink: 0, mt: 0.25 }}
        onClick={async () => setOutcome(await copyOrSelect(url, () => field.current?.select()))}
      >
        Copy link
      </Button>
    </Stack>
  );
}
