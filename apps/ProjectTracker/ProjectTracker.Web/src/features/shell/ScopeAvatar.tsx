import Box from '@mui/material/Box';
import { identityText, radius, systemIdentityColor } from '../../theme/tokens';
import { identityColor } from './identity';

interface ScopeAvatarProps {
  /** The scope's or person's id, which picks the color; `system` for System's neutral one. */
  id: string | 'system';
  /** The letters to show: a scope's initial or a person's initials. */
  letters: string;
  /** A square (an organization, a project) or a circle (a person). */
  shape?: 'square' | 'circle';
  size?: number;
}

/**
 * An organization's or project's initial in a colored square, or a person's initials in a circle (GU-165). Decorative:
 * the name next to it, or the button holding it, says what it is. The letters are drawn by CSS (`::before`), so they are
 * no part of the text around them: a link reads "Website", not "WWebsite", for tests and screen readers alike.
 */
export function ScopeAvatar({ id, letters, shape = 'square', size = 24 }: ScopeAvatarProps) {
  return (
    <Box
      component="span"
      aria-hidden="true"
      data-letters={letters}
      sx={{
        display: 'inline-grid',
        placeItems: 'center',
        flex: 'none',
        width: size,
        height: size,
        borderRadius: shape === 'circle' ? '50%' : `${radius.control}px`,
        bgcolor: id === 'system' ? systemIdentityColor : identityColor(id),
        color: identityText,
        // The theme's type, not a size worked out here: small avatars caption, larger ones subtitle2
        typography: size <= 24 ? 'caption' : 'subtitle2',
        fontWeight: 700,
        lineHeight: 1,
        userSelect: 'none',
        '&::before': { content: 'attr(data-letters)' },
      }}
    />
  );
}
