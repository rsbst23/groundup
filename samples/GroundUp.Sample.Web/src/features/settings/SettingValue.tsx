import Chip from '@mui/material/Chip';
import Stack from '@mui/material/Stack';
import Typography from '@mui/material/Typography';
import type { SettingDefinitionDto } from '../../api/types';
import { displayValue } from './settingDisplay';

/** A setting's value as text, chips, "Set (secret)" or "—" (GU-91 mockup 3). */
export function SettingValue({ definition, value }: { definition: SettingDefinitionDto; value: string | null }) {
  const shown = displayValue(definition, value);
  switch (shown.kind) {
    case 'none':
      return <Typography variant="body2" color="text.secondary">—</Typography>;
    case 'secret':
      return <Typography variant="body2" color="text.secondary">Set (secret)</Typography>;
    case 'chips':
      return (
        <Stack direction="row" spacing={0.5} sx={{ flexWrap: 'wrap' }}>
          {shown.labels.map((label) => (
            <Chip key={label} size="small" label={label} />
          ))}
        </Stack>
      );
    default:
      return <Typography variant="body2" sx={{ wordBreak: 'break-word' }}>{shown.text}</Typography>;
  }
}