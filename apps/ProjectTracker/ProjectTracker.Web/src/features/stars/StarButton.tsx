import Alert from '@mui/material/Alert';
import Box from '@mui/material/Box';
import IconButton from '@mui/material/IconButton';
import Snackbar from '@mui/material/Snackbar';
import Tooltip from '@mui/material/Tooltip';
import { Star } from 'lucide-react';
import { useState } from 'react';
import { iconSize } from '../../theme/tokens';
import { starErrorText, useIsStarred, useToggleStar, type StarTarget } from './starsQuery';

/** What the buttons are called (Requirement 2): kept in one place, ready for localization. */
const STAR_TEXT = {
  star: 'Star project',
  unstar: 'Remove star',
  starNamed: (name: string) => `Star ${name}`,
  unstarNamed: (name: string) => `Remove star from ${name}`,
};

interface StarButtonProps {
  organizationId: string;
  project: StarTarget;
  /** `named` puts the project's name in the button's name (a row of a list, where many buttons show). */
  naming?: 'plain' | 'named';
  size?: 'toolbar' | 'inline';
}

/**
 * A project's star (GU-122, design 4), as Jira's: an empty star to star it, a filled one to remove the star. The state
 * is in the name and `aria-pressed`, never in the color alone. A change shows at once; when the server refuses it the
 * star goes back and a message says why.
 */
export function StarButton({ organizationId, project, naming = 'plain', size = 'toolbar' }: StarButtonProps) {
  const starred = useIsStarred(organizationId, project.projectId);
  const toggle = useToggleStar(organizationId);
  const [error, setError] = useState<string | null>(null);
  const label =
    naming === 'named' ? (starred ? STAR_TEXT.unstarNamed(project.name) : STAR_TEXT.starNamed(project.name)) : starred ? STAR_TEXT.unstar : STAR_TEXT.star;

  return (
    <>
      <Tooltip title={label}>
        <IconButton
          aria-label={label}
          aria-pressed={starred}
          size={size === 'inline' ? 'small' : 'medium'}
          onClick={(event) => {
            // A row's star must not open the row's link
            event.preventDefault();
            event.stopPropagation();
            toggle.mutate({ project, star: !starred }, { onError: (e) => setError(starErrorText(e)) });
          }}
        >
          <Box component="span" sx={{ display: 'inline-flex', color: starred ? 'star.main' : 'text.secondary' }}>
            <Star size={iconSize[size]} fill={starred ? 'currentColor' : 'none'} />
          </Box>
        </IconButton>
      </Tooltip>
      <Snackbar open={error !== null} autoHideDuration={6000} onClose={() => setError(null)} anchorOrigin={{ vertical: 'bottom', horizontal: 'center' }}>
        <Alert severity="error" variant="filled" onClose={() => setError(null)} sx={{ width: '100%' }}>
          {error}
        </Alert>
      </Snackbar>
    </>
  );
}
