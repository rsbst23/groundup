import ListItemIcon from '@mui/material/ListItemIcon';
import ListItemText from '@mui/material/ListItemText';
import ListSubheader from '@mui/material/ListSubheader';
import MenuItem from '@mui/material/MenuItem';
import { useColorScheme } from '@mui/material/styles';
import { Check } from 'lucide-react';
import { colorSchemeConfig, themeModes, type ThemeMode } from '../../theme/colorSchemeConfig';
import { iconSize } from '../../theme/tokens';

/**
 * Theme: Light, Dark or System (GU-164), kept in this browser; in the account menu (GU-165). Until MUI has read the
 * stored choice (`mode` undefined on the first render), System shows as chosen, as it is the default.
 */
export function ThemeChoice({ onChosen }: { onChosen: () => void }) {
  const { mode, setMode } = useColorScheme();
  const current: ThemeMode = mode ?? colorSchemeConfig.defaultMode;
  return (
    <>
      <ListSubheader>Theme</ListSubheader>
      {themeModes.map((choice) => (
        <MenuItem
          key={choice.mode}
          dense
          role="menuitemradio"
          aria-checked={current === choice.mode}
          onClick={() => {
            setMode(choice.mode);
            onChosen();
          }}
        >
          <ListItemIcon>{current === choice.mode && <Check size={iconSize.inline} />}</ListItemIcon>
          <ListItemText primary={choice.label} />
        </MenuItem>
      ))}
    </>
  );
}
