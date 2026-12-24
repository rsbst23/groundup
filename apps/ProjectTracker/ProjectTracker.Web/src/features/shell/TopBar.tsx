import Box from '@mui/material/Box';
import Button from '@mui/material/Button';
import Link from '@mui/material/Link';
import Toolbar from '@mui/material/Toolbar';
import Tooltip from '@mui/material/Tooltip';
import Typography from '@mui/material/Typography';
import { useRouter } from '@tanstack/react-router';
import { Plus } from 'lucide-react';
import { lazy, Suspense } from 'react';
import { scopeHref } from '../../routing/addresses';
import { iconSize } from '../../theme/tokens';
import { handlePlainClick } from '../scopes/scopeHref';
import { AccountMenu } from './AccountMenu';
import { GearMenu } from './GearMenu';
import { OrganizationSwitcher } from './OrganizationSwitcher';
import { useShellScopes } from './useShellScopes';

/** The developer tools, only on the dev server: a production build has no code for them (as the router devtools). */
const DeveloperPanel = import.meta.env.DEV ? lazy(() => import('./DeveloperPanel')) : null;

interface TopBarProps {
  /** Opens Create issue (an organization is open). */
  onCreate: () => void;
}

/**
 * The top bar (GU-165, design §3), as Jira's: the product and the organization switcher, + Create, then the developer
 * tools (dev server only), the settings gear and the account menu. The location text stays until the project header's breadcrumb replaces it (task 4).
 */
export function TopBar({ onCreate }: TopBarProps) {
  const router = useRouter();
  const { organization, project, inSystem } = useShellScopes();
  // Where the tab is (GU-117): the organization, and the project inside it
  const where = inSystem ? ['System'] : [organization?.scope.name, project?.scope.name].filter((n): n is string => Boolean(n));
  const home = organization ? (scopeHref(organization.scope, organization.chain, 'for-you') ?? '/') : '/';
  const homeHref = router.buildLocation({ to: home }).publicHref;

  return (
    <Toolbar sx={{ gap: 1 }}>
      <Link
        href={homeHref}
        color="inherit"
        underline="none"
        variant="subtitle1"
        sx={{ mr: 1, whiteSpace: 'nowrap' }}
        onClick={(event) => handlePlainClick(event, () => void router.navigate({ href: home }))}
      >
        Project Tracker
      </Link>
      <OrganizationSwitcher />
      {organization ? (
        <Button variant="contained" size="small" startIcon={<Plus size={iconSize.inline} />} onClick={onCreate} sx={{ ml: 1 }}>
          Create
        </Button>
      ) : (
        <Tooltip title="Issues are created in an organization's projects: open an organization first">
          <span>
            <Button variant="contained" size="small" startIcon={<Plus size={iconSize.inline} />} disabled sx={{ ml: 1 }}>
              Create
            </Button>
          </span>
        </Tooltip>
      )}
      {where.length > 0 && (
        <Typography variant="body2" color="text.secondary" aria-label="Current scope" sx={{ ml: 2 }} noWrap>
          {where.join(' › ')}
        </Typography>
      )}
      <Box sx={{ flexGrow: 1 }} />
      {DeveloperPanel && (
        <Suspense fallback={null}>
          <DeveloperPanel />
        </Suspense>
      )}
      <GearMenu />
      <AccountMenu />
    </Toolbar>
  );
}
