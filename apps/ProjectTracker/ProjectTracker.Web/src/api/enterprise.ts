import { apiFetch } from './client';
import { segment } from './query';
import type { InvitationDto, SentInvitationDto } from './types';

/** GET /api/organizations/enterprise/creation (GU-69): whether the caller may create one now. */
export interface EnterpriseCreationOptions {
  allowed: boolean;
  /** Why not: SYSTEM_ADMIN_REQUIRED, EMAIL_NOT_VERIFIED, ENTERPRISE_NOT_CONFIGURED or INVITATION_URL_NOT_CONFIGURED. */
  reasonCode: string | null;
  /** An organization's address with a {slug} placeholder (http://{slug}.localhost:5173), when configured. */
  addressPattern: string | null;
}

/** What a new enterprise organization asks for. */
export interface NewEnterpriseOrganization {
  name: string;
  slug: string;
  firstAdminEmail: string;
}

/** A newly created enterprise organization. The realm name is never part of it. */
export interface EnterpriseOrganizationDto {
  id: string;
  name: string;
  slug: string;
  /** Its own address (https://acme.example.com). */
  address: string;
  firstAdminEmail: string;
  firstAdminInvitationSent: boolean;
  /** The first admin's accept link, shown once to the creator to pass on (GU-69 part 3). */
  firstAdminAcceptUrl: string;
}

/**
 * An enterprise organization the signed-in person created (GU-69 part 3), with its latest first-admin invitation
 * (no link), so a self-service creator can follow and resend it.
 */
export interface CreatedEnterpriseOrganizationDto {
  id: string;
  name: string;
  slug: string;
  /** Its own address; null when the deployment's public URL is not set. */
  address: string | null;
  firstAdminInvitation: InvitationDto | null;
}

/** GET /api/organizations/enterprise/{id}/realm-status (GU-69 part 2): the organization's realm, for System Admins. */
export interface EnterpriseRealmStatus {
  /** When registration closed after the first admin joined; null while it is open. */
  registrationClosedAt: string | null;
  /** The realm's own console, where its Tenant Admins connect the company's identity provider. */
  consoleUrl: string | null;
}

const BASE = '/api/organizations/enterprise';

export async function getEnterpriseCreationOptions(signal?: AbortSignal): Promise<EnterpriseCreationOptions> {
  return (await apiFetch<EnterpriseCreationOptions>(`${BASE}/creation`, { signal })).data;
}

/**
 * POST /api/organizations/enterprise: creates the organization with its own realm, and emails its first admin an
 * invitation on the organization's host. 400 carries field errors (name, slug, firstAdminEmail); 409 SLUG_COLLISION
 * (the slug is the host, so it is never changed to a free one); 422 ENTERPRISE_LIMIT_REACHED or *_NOT_CONFIGURED.
 */
export async function createEnterpriseOrganization(organization: NewEnterpriseOrganization): Promise<EnterpriseOrganizationDto> {
  return (await apiFetch<EnterpriseOrganizationDto>(BASE, { method: 'POST', body: organization })).data;
}

/** The enterprise organizations the signed-in person created, by name (GU-69 part 3). */
export async function listCreatedByMe(signal?: AbortSignal): Promise<CreatedEnterpriseOrganizationDto[]> {
  return (await apiFetch<CreatedEnterpriseOrganizationDto[]>(`${BASE}/created-by-me`, { signal })).data;
}

/** The organization's latest first-admin invitation (System Admins, and its creator until a first admin joins); 404 when it has none. */
export async function getFirstAdminInvitation(tenantId: string, signal?: AbortSignal): Promise<InvitationDto> {
  return (await apiFetch<InvitationDto>(`${BASE}/${segment(tenantId)}/first-admin-invitation`, { signal })).data;
}

/** Whether the organization's realm has closed registration, and its console's address (System Admins). */
export async function getEnterpriseRealmStatus(tenantId: string, signal?: AbortSignal): Promise<EnterpriseRealmStatus> {
  return (await apiFetch<EnterpriseRealmStatus>(`${BASE}/${segment(tenantId)}/realm-status`, { signal })).data;
}

/** Sends the pending first-admin invitation again with a new link (returned once); the old link stops working. */
export async function resendFirstAdminInvitation(tenantId: string): Promise<SentInvitationDto> {
  return (await apiFetch<SentInvitationDto>(`${BASE}/${segment(tenantId)}/first-admin-invitation/resend`, { method: 'POST' })).data;
}

/** Revokes the pending first-admin invitation. */
export async function revokeFirstAdminInvitation(tenantId: string): Promise<void> {
  await apiFetch<unknown>(`${BASE}/${segment(tenantId)}/first-admin-invitation/revoke`, { method: 'POST' });
}

/** Invites a new first admin after a revoke, while the organization has no admin; the link is returned once. */
export async function inviteFirstAdmin(tenantId: string, email: string): Promise<SentInvitationDto> {
  return (await apiFetch<SentInvitationDto>(`${BASE}/${segment(tenantId)}/first-admin-invitation`, { method: 'POST', body: { email } })).data;
}

/** The slug the form suggests from a name: lower-case letters, digits and single hyphens, at most 63 (a host label). */
export function suggestSlug(name: string): string {
  return name
    .toLowerCase()
    .normalize('NFKD')
    .replace(/[\u0300-\u036f]/g, '')
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, 63)
    .replace(/-+$/, '');
}

/** The organization's address for a slug, from the pattern the API gives (null when not configured). */
export function addressOf(pattern: string | null, slug: string): string | null {
  return pattern && slug ? pattern.replace('{slug}', slug) : null;
}

/** Why creating one is not offered, in words. */
export function creationRefusal(reasonCode: string | null): string {
  switch (reasonCode) {
    case 'SYSTEM_ADMIN_REQUIRED':
      return 'Only a System Admin can create an enterprise organization.';
    case 'EMAIL_NOT_VERIFIED':
      return 'Verify your email address with the identity provider first.';
    case 'ENTERPRISE_NOT_CONFIGURED':
      return 'Enterprise organizations are not set up on this deployment (the provisioning credential or auth.application.public-url).';
    case 'INVITATION_URL_NOT_CONFIGURED':
      return 'Invitations are not set up (auth.invitations.accept-url).';
    default:
      return 'Creating an enterprise organization is not available.';
  }
}
