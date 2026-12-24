import {
  Activity,
  BadgeCheck,
  Building2,
  FolderKanban,
  History,
  Info,
  KeyRound,
  LayoutGrid,
  Link,
  ListTree,
  LogIn,
  MailPlus,
  ScrollText,
  SlidersHorizontal,
  UserCheck,
  UserRound,
  Users,
  type LucideIcon,
} from 'lucide-react';
import type { MeDto, ScopeItemDto } from '../../api/types';
import { scopeHref } from '../../routing/addresses';
import { can, PermissionKeys } from '../access/permissions';
import { hasTag, SCOPE_TAG } from './scopeTags';

/**
 * The settings areas (GU-166), as Jira's settings pages: each area's pages in groups. A menu shows only the pages the
 * person may open (Q2). The titles, groups and labels are here, in one place.
 */
export type SettingsAreaKind = 'organization' | 'project' | 'system' | 'personal';

/** A page of an area and the permissions that open it (any one of them); none means every member may open it. */
export interface AreaPage {
  label: string;
  page: string;
  icon: LucideIcon;
  anyOf?: readonly string[];
}

/** A group of an area's pages, with its heading (none for an area with a single group). */
export interface AreaGroup {
  title: string | null;
  pages: readonly AreaPage[];
}

/** An entry of an area's menu: a page the person may open, at its address. */
export interface AreaEntry {
  label: string;
  href: string;
  icon: LucideIcon;
}

/** An area's menu: its title, the scope's name under it, and its groups of entries (no empty group). */
export interface SettingsArea {
  title: string;
  subtitle: string | null;
  groups: { title: string | null; entries: AreaEntry[] }[];
}

const members: AreaPage = { label: 'Members', page: 'admin/members', icon: Users, anyOf: [PermissionKeys.MembersRead, PermissionKeys.RolesAssign] };
const roles: AreaPage = { label: 'Roles', page: 'admin/roles', icon: BadgeCheck, anyOf: [PermissionKeys.RolesRead] };
const policies: AreaPage = { label: 'Policies', page: 'admin/policies', icon: ScrollText, anyOf: [PermissionKeys.PoliciesRead] };
// The settings page says itself what can be read; it opens for everyone
const settings: AreaPage = { label: 'Settings', page: 'admin/settings', icon: SlidersHorizontal };
// Who can open the scope (GU-116): anyone who may enter it may read it
const access: AreaPage = { label: 'Access', page: 'admin/access', icon: UserCheck };

const signIn: AreaPage = { label: 'Sign-in', page: 'admin/sign-in', icon: LogIn, anyOf: [PermissionKeys.SignInRead] };
const projects: AreaPage = { label: 'Projects', page: 'admin/projects', icon: FolderKanban };
const invitations: AreaPage = { label: 'Invitations', page: 'admin/invitations', icon: MailPlus, anyOf: [PermissionKeys.InvitationsRead] };
const joinLinks: AreaPage = { label: 'Join links', page: 'admin/join-links', icon: Link, anyOf: [PermissionKeys.JoinLinksRead] };
const auditLog: AreaPage = { label: 'Audit log', page: 'admin/audit', icon: History, anyOf: [PermissionKeys.AuditRead] };
const events: AreaPage = { label: 'Events', page: 'admin/events', icon: Activity, anyOf: [PermissionKeys.EventsRead] };

/**
 * An organization's groups (Requirement 2): Sign-in only in an enterprise organization (GU-69 part 2); Join links only
 * in a standard one, the API refuses them in an enterprise one (GU-162); Access only in a child organization, whose
 * parent's members can be given a role in it (GU-116).
 */
function organizationGroups(organization: ScopeItemDto, chain: readonly ScopeItemDto[]): AreaGroup[] {
  const enterprise = hasTag(organization.tags, SCOPE_TAG.enterprise);
  const child = chain[0]?.levelKey === 'tenant';
  return [
    { title: 'Organization', pages: [...(enterprise ? [signIn] : []), projects] },
    { title: 'People', pages: [members, invitations, ...(enterprise ? [] : [joinLinks]), ...(child ? [access] : [])] },
    { title: 'Access control', pages: [roles, policies] },
    { title: 'Configuration', pages: [settings] },
    { title: 'Activity', pages: [auditLog, events] },
  ];
}

/** A project's pages (Requirement 3), one group; Access only where the parent can give its members a role (GU-116). */
function projectGroups(hasAccessPage: boolean): AreaGroup[] {
  return [
    {
      title: null,
      pages: [
        { label: 'Details', page: 'admin/project', icon: Info },
        // GU-40: the project's areas and who can see their issues
        { label: 'Areas', page: 'admin/areas', icon: LayoutGrid },
        members,
        ...(hasAccessPage ? [access] : []),
        roles,
        policies,
        settings,
      ],
    },
  ];
}

function opens(page: AreaPage, me: MeDto | null): boolean {
  return !page.anyOf || page.anyOf.some((key) => can(me, key));
}

function build(title: string, groups: readonly AreaGroup[], scope: ScopeItemDto, chain: readonly ScopeItemDto[], me: MeDto | null): SettingsArea {
  return {
    title,
    subtitle: scope.name,
    groups: groups
      .map((group) => ({
        title: group.title,
        entries: group.pages.flatMap((page) => {
          const href = scopeHref(scope, chain, page.page);
          return href !== null && opens(page, me) ? [{ label: page.label, href, icon: page.icon }] : [];
        }),
      }))
      .filter((group) => group.entries.length > 0),
  };
}

/** System administration's groups (Requirement 4): System Admins hold every permission there. */
const systemGroups: readonly AreaGroup[] = [
  { title: 'Organizations', pages: [{ label: 'Organizations', page: 'admin/organizations', icon: Building2 }] },
  { title: 'People and access', pages: [members, roles, policies] },
  {
    title: 'Configuration',
    pages: [settings, { label: 'Setting definitions', page: 'admin/settings-definitions', icon: ListTree }, { label: 'Sign-in keys', page: 'admin/sign-in-keys', icon: KeyRound }],
  },
  { title: 'Activity', pages: [auditLog, events] },
];

const SYSTEM_SCOPE: ScopeItemDto = { levelKey: 'system', scopeId: '', name: 'System' };

/** System administration, for System Admins only (no entries for anyone else). */
export function systemArea(me: MeDto | null): SettingsArea {
  const area = build('System administration', systemGroups, SYSTEM_SCOPE, [], me);
  return me?.isSystemAdmin ? { ...area, subtitle: null } : { ...area, subtitle: null, groups: [] };
}

/** Personal settings (Requirement 5): one page, Profile, at the Session page's address. */
export function personalArea(): SettingsArea {
  return { title: 'Personal settings', subtitle: null, groups: [{ title: null, entries: [{ label: 'Profile', href: '/session', icon: UserRound }] }] };
}

/** Organization settings, from the person's permissions in the organization. */
export function organizationArea(organization: ScopeItemDto, chain: readonly ScopeItemDto[], me: MeDto | null): SettingsArea {
  return build('Organization settings', organizationGroups(organization, chain), organization, chain, me);
}

/** A project's Project settings, from the person's permissions in the project. */
export function projectArea(project: ScopeItemDto, chain: readonly ScopeItemDto[], me: MeDto | null, hasAccessPage: boolean): SettingsArea {
  return build('Project settings', projectGroups(hasAccessPage), project, chain, me);
}

/** The address an area opens on: its first entry (Requirements 2.3 and 3.4); null when it has none. */
export function firstPage(area: SettingsArea): string | null {
  return area.groups[0]?.entries[0]?.href ?? null;
}

/**
 * Whether the gear shows Organization settings (Q9, as Jira's: for administrators): the person may open at least one
 * of its pages that needs a permission. Projects, Settings and Access, which every member may open, do not count.
 */
export function isOrganizationAdmin(organization: ScopeItemDto, chain: readonly ScopeItemDto[], me: MeDto | null): boolean {
  return organizationGroups(organization, chain).some((group) => group.pages.some((page) => page.anyOf !== undefined && opens(page, me)));
}

/**
 * The area a route is in (design §2), from its route id: a project's administration, an organization's, System's, or
 * the Session page (Personal settings). Null for every other page.
 */
export function areaForRoute(routeId: string): SettingsAreaKind | null {
  if (routeId.startsWith('/$org/projects/$key/admin/')) {
    return 'project';
  }
  if (routeId.startsWith('/$org/admin/')) {
    return 'organization';
  }
  if (routeId.startsWith('/system/admin/')) {
    return 'system';
  }
  if (routeId === '/session') {
    return 'personal';
  }
  return null;
}

/**
 * Whether a link is the current page (design §4): the same route path, or, with `prefix`, a page under it (a role's
 * page `/acme/admin/roles/{id}` selects Roles). Both are route paths, the current one through `canonicalPathname`.
 */
export function selects(current: string, target: string, prefix: boolean): boolean {
  const path = target.replace(/\/+$/, '');
  return current === path || current === `${path}/` || (prefix && current.startsWith(`${path}/`));
}
