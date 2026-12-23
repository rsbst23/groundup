import type { MeDto, MyTenantDto, ScopeItemDto } from '../../api/types';
import { scopeHref } from '../../routing/addresses';
import { can, missingPermissionText, PermissionKeys } from '../access/permissions';
import { hasTag, SCOPE_TAG } from './scopeTags';

/** One entry of a shell menu (GU-117): where it goes, and why it is disabled when it is. */
export interface ShellItem {
  label: string;
  /** The address; null when the scope has no address (a missing key). */
  href: string | null;
  enabled: boolean;
  /** For a disabled item: the permission it needs. */
  reason?: string;
}

/** A page of a scope's administration and the permissions that open it (any one of them). */
interface PageDef {
  label: string;
  page: string;
  anyOf?: readonly string[];
}

// Members also opens for someone who may only add people (the page's add-only view)
const members: PageDef = { label: 'Members', page: 'admin/members', anyOf: [PermissionKeys.MembersRead, PermissionKeys.RolesAssign] };
const roles: PageDef = { label: 'Roles', page: 'admin/roles', anyOf: [PermissionKeys.RolesRead] };
const policies: PageDef = { label: 'Policies', page: 'admin/policies', anyOf: [PermissionKeys.PoliciesRead] };
// The settings page says itself what can be read; it opens for everyone
const settings: PageDef = { label: 'Settings', page: 'admin/settings' };

/** The gear's Organization section (D6). */
const organizationPages: readonly PageDef[] = [
  members,
  { label: 'Invitations', page: 'admin/invitations', anyOf: [PermissionKeys.InvitationsRead] },
  { label: 'Join links', page: 'admin/join-links', anyOf: [PermissionKeys.JoinLinksRead] },
  roles,
  policies,
  settings,
  { label: 'Projects', page: 'admin/projects' },
  { label: 'Events', page: 'admin/events', anyOf: [PermissionKeys.EventsRead] },
  { label: 'Audit log', page: 'admin/audit', anyOf: [PermissionKeys.AuditRead] },
];

/** An enterprise organization's sign-in (GU-69 part 2): who may join, and the company's sign-in. */
const signIn: PageDef = { label: 'Sign-in', page: 'admin/sign-in', anyOf: [PermissionKeys.SignInRead] };

/** A project's Project settings (D6); Access only where the parent can give its members a role (GU-116). */
const projectPages: readonly PageDef[] = [
  { label: 'Details', page: 'admin/project' },
  // GU-40: the project's areas and who can see their issues
  { label: 'Areas', page: 'admin/areas' },
  members,
  { label: 'Access', page: 'admin/access' },
  roles,
  policies,
  settings,
];

/** The gear's System section, for System Admins (who hold every permission there). */
const systemPages: readonly PageDef[] = [
  { label: 'Members', page: 'admin/members' },
  { label: 'Roles', page: 'admin/roles' },
  { label: 'Policies', page: 'admin/policies' },
  { label: 'Settings', page: 'admin/settings' },
  { label: 'Settings definitions', page: 'admin/settings-definitions' },
  { label: 'Organizations', page: 'admin/organizations' },
  { label: 'Sign-in keys', page: 'admin/sign-in-keys' },
  { label: 'Events', page: 'admin/events' },
  { label: 'Audit log', page: 'admin/audit' },
];

function itemsFor(defs: readonly PageDef[], scope: ScopeItemDto, chain: readonly ScopeItemDto[], me: MeDto | null): ShellItem[] {
  return defs.map((def) => {
    const allowed = !def.anyOf || def.anyOf.some((key) => can(me, key));
    return {
      label: def.label,
      href: scopeHref(scope, chain, def.page),
      enabled: allowed,
      reason: allowed ? undefined : missingPermissionText(def.anyOf![0]!),
    };
  });
}

/**
 * The gear's Organization items, from the session in the organization's scope. A child organization
 * also has Access: its parent's members can be given a role in it (GU-116). An enterprise organization also has
 * Sign-in, after Join links (GU-69 part 2).
 */
export function organizationItems(organization: ScopeItemDto, chain: readonly ScopeItemDto[], me: MeDto | null): ShellItem[] {
  const base = hasTag(organization.tags, SCOPE_TAG.enterprise)
    ? [...organizationPages.slice(0, 3), signIn, ...organizationPages.slice(3)]
    : organizationPages;
  const defs = chain[0]?.levelKey === 'tenant' ? [...base.slice(0, 1), { label: 'Access', page: 'admin/access' }, ...base.slice(1)] : base;
  return itemsFor(defs, organization, chain, me);
}

/** A project's Project settings items, from the session in the project's scope. */
export function projectItems(project: ScopeItemDto, chain: readonly ScopeItemDto[], me: MeDto | null, hasAccessPage: boolean): ShellItem[] {
  const defs = hasAccessPage ? projectPages : projectPages.filter((d) => d.page !== 'admin/access');
  return itemsFor(defs, project, chain, me);
}

/** The gear's System items; empty for anyone but a System Admin. */
export function systemItems(me: MeDto | null): ShellItem[] {
  if (!me?.isSystemAdmin) {
    return [];
  }
  return itemsFor(systemPages, { levelKey: 'system', scopeId: '', name: 'System' }, [], me);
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
