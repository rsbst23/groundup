import Button, { type ButtonProps } from '@mui/material/Button';
import Link, { type LinkProps } from '@mui/material/Link';
import { useRouter } from '@tanstack/react-router';
import type { ReactNode } from 'react';
import { handlePlainClick } from '../features/scopes/scopeHref';
import { useAdminPath } from './adminPaths';

/** Links between administration pages of the current scope (GU-117); see adminPaths.ts. */

type Search = Record<string, unknown>;

interface AdminLinkProps extends Omit<LinkProps, 'href'> {
  /** The page in the current scope's administration (`roles/123`). */
  page: string;
  search?: Search;
  children: ReactNode;
}

/** A real link to an administration page of the current scope (Ctrl-click opens a new tab). */
export function AdminLink({ page, search, children, onClick, ...props }: AdminLinkProps) {
  const router = useRouter();
  const to = useAdminPath()(page);
  const location = router.buildLocation({ to: to as never, search: (search ?? {}) as never });
  return (
    <Link
      {...props}
      href={location.publicHref}
      onClick={(event) => {
        onClick?.(event);
        handlePlainClick(event, () => void router.navigate({ to: to as never, search: (search ?? {}) as never }));
      }}
    >
      {children}
    </Link>
  );
}

interface HrefButtonProps extends Omit<ButtonProps, 'href'> {
  /** An app address (`/acme/admin/settings/demo.count`). */
  href: string;
}

/** A button that is a real link to an app address, for example the same page in another scope. */
export function HrefButton({ href, onClick, ...props }: HrefButtonProps) {
  const router = useRouter();
  return (
    <Button
      {...props}
      href={router.buildLocation({ to: href as never }).publicHref}
      onClick={(event) => {
        onClick?.(event);
        handlePlainClick(event, () => void router.navigate({ href }));
      }}
    />
  );
}
