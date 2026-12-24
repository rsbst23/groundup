import Box from '@mui/material/Box';
import ButtonBase from '@mui/material/ButtonBase';
import IconButton from '@mui/material/IconButton';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import useMediaQuery from '@mui/material/useMediaQuery';
import { Search } from 'lucide-react';
import { iconSize } from '../../theme/tokens';
import { useShellScopes } from '../shell/useShellScopes';
import { SearchPanel } from './SearchPanel';
import { useQuickSearch } from './useQuickSearch';

const LABEL = 'Search';
const HINT = 'Search (/ or Ctrl K)';

/**
 * The top bar's search (GU-169), as Jira's: a box on wide screens and an icon button below about 1100px, both named
 * Search, with the panel and the keys (`/`, Ctrl K). Only inside an organization (Q7): on System pages and signed out
 * there is no control and the keys do nothing.
 */
export function QuickSearch() {
  const { organization, project } = useShellScopes();
  const search = useQuickSearch(organization !== null);
  const compact = useMediaQuery('(max-width:1099.95px)');
  if (!organization) {
    return null;
  }
  return (
    <>
      {compact ? (
        <Tooltip title={HINT}>
          <IconButton aria-label={LABEL} onClick={search.openSearch} sx={{ ml: 1 }}>
            <Search size={iconSize.toolbar} />
          </IconButton>
        </Tooltip>
      ) : (
        <Tooltip title={HINT}>
          <ButtonBase
            aria-label={LABEL}
            aria-haspopup="dialog"
            onClick={search.openSearch}
            sx={{
              display: 'flex',
              alignItems: 'center',
              gap: 1,
              ml: 1,
              width: 260,
              height: 32,
              px: 1.5,
              borderRadius: 1,
              border: 1,
              borderColor: 'border.control',
              bgcolor: 'background.subtle',
              color: 'text.secondary',
              justifyContent: 'flex-start',
            }}
          >
            <Search size={iconSize.inline} aria-hidden />
            <Typography variant="body2" component="span" sx={{ flex: 1, textAlign: 'left', color: 'inherit' }}>
              {LABEL}
            </Typography>
            <Box component="kbd" aria-hidden sx={{ fontFamily: 'fontFamilyMono', typography: 'caption', px: 0.75, border: 1, borderColor: 'divider', borderRadius: 0.5 }}>
              /
            </Box>
          </ButtonBase>
        </Tooltip>
      )}
      {search.open && <SearchPanel organization={organization} project={project} onClose={search.closeSearch} />}
    </>
  );
}
