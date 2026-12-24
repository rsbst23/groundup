import type { MyTenantDto } from '../../api/types';

/** One entry of a shell menu (GU-117): where it goes, and why it is disabled when it is. */
export interface ShellItem {
  label: string;
  /** The address; null when the scope has no address (a missing key). */
  href: string | null;
  enabled: boolean;
  /** For a disabled item: the permission it needs. */
  reason?: string;
}

/** The gear's Developer items: the development tools, only while running the dev server. */
export function developerItems(isDevelopment: boolean): ShellItem[] {
  if (!isDevelopment) {
    return [];
  }
  return [
    { label: 'Setup', href: '/wizard', enabled: true },
    { label: 'Diagnostics', href: '/diagnostics', enabled: true },
    { label: 'Mailbox', href: '/mailbox', enabled: true },
  ];
}

/** Where Switch organization takes a person: the address, and whether it is another host. */
export interface OrganizationLink {
  href: string;
  otherHost: boolean;
}

/**
 * An organization's For you page for Switch organization (D6): an enterprise organization on its own
 * host (`acme.example.com/for-you`), a community one on the shared host (`/acme/for-you`). `hostSlug`
 * is the organization this host names, when it names one; the shared host is this host without it.
 */
export function organizationLink(
  tenant: Pick<MyTenantDto, 'slug' | 'subdomain'>,
  location: { protocol: string; host: string },
  hostSlug: string | null,
): OrganizationLink {
  const sharedHost = hostSlug && location.host.startsWith(`${hostSlug}.`) ? location.host.slice(hostSlug.length + 1) : location.host;
  if (tenant.subdomain) {
    return { href: `${location.protocol}//${tenant.subdomain}.${sharedHost}/for-you`, otherHost: true };
  }
  if (hostSlug) {
    return { href: `${location.protocol}//${sharedHost}/${tenant.slug}/for-you`, otherHost: true };
  }
  return { href: `/${tenant.slug}/for-you`, otherHost: false };
}
