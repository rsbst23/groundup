import { apiFetch } from './client';
import { ApiError, REAUTH_REQUIRED } from './errors';
import { withQuery } from './query';
import type {
  CreatedOrganizationDto,
  LeaveTenantResultDto,
  LogoutResultDto,
  MeDto,
  MyTenantDto,
  SignInStartDto,
} from './types';

/**
 * The signed-in session, or null when nobody is signed in (401 is a normal state here, not an error).
 * `scope` (GU-112) describes the session in that scope; null is the token's default. A scope the user
 * cannot open throws (404 SCOPE_NOT_FOUND, 400 INVALID_SCOPE), and so does REAUTH_REQUIRED for a
 * scope whose organization needs its own sign-in: the user is still signed in.
 */
export async function getMe(signal?: AbortSignal, scope: string | null = null): Promise<MeDto | null> {
  try {
    return (await apiFetch<MeDto>('/auth/me', { signal, scope })).data;
  } catch (error) {
    if (error instanceof ApiError && error.status === 401 && !(scope && error.errorCode === REAUTH_REQUIRED)) {
      return null;
    }
    throw error;
  }
}

/**
 * The signed-in user's organizations. Empty when the API answers 401, which it also does for an
 * identity-provider token on the tenant picker (that token is signed in but is not a GroundUp user yet).
 */
export async function getMyTenants(signal?: AbortSignal): Promise<MyTenantDto[]> {
  try {
    return (await apiFetch<MyTenantDto[]>('/auth/me/tenants', { signal })).data ?? [];
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) {
      return [];
    }
    throw error;
  }
}

/**
 * POST /auth/login. `returnUrl` is where the callback sends the browser afterwards (GU-87);
 * `forceLogin` makes Keycloak ask for the password even with a live session.
 */
export async function login(options: {
  returnUrl: string;
  forceLogin?: boolean;
  system?: boolean;
  passwordSignIn?: boolean;
}): Promise<SignInStartDto> {
  const path = withQuery('/auth/login', {
    forceLogin: options.forceLogin ? 'true' : undefined,
    // GU-117: a System Admin's sign-in through the shared realm (not on an enterprise organization's host)
    system: options.system ? 'true' : undefined,
    // GU-69 part 2: the realm's own sign-in page instead of the company's
    passwordSignIn: options.passwordSignIn ? 'true' : undefined,
    returnUrl: options.returnUrl,
  });
  return (await apiFetch<SignInStartDto>(path, { method: 'POST' })).data;
}

/**
 * POST /auth/signup. With an organization name the user founds that organization; without one it
 * is a simple sign-up into the configured default tenant.
 */
export async function signup(options: { returnUrl: string; organizationName?: string }): Promise<SignInStartDto> {
  const path = withQuery('/auth/signup', { returnUrl: options.returnUrl });
  const body = options.organizationName ? { organizationName: options.organizationName } : {};
  return (await apiFetch<SignInStartDto>(path, { method: 'POST', body })).data;
}

/** POST /auth/set-tenant: makes the organization the session's current tenant (the cookie is replaced). */
export async function setTenant(tenantId: string): Promise<void> {
  await apiFetch<unknown>('/auth/set-tenant', { method: 'POST', body: { tenantId } });
}

/**
 * POST /auth/set-scope (GU-105): makes the scope the session's current one (the cookie is replaced).
 * System gives a session without a tenant; a tenant is the same as set-tenant.
 */
export async function setScope(scope: { levelKey: string; scopeId: string }): Promise<void> {
  await apiFetch<unknown>('/auth/set-scope', { method: 'POST', body: { levelKey: scope.levelKey, scopeId: scope.scopeId } });
}

/** POST /auth/refresh: issues a new token for the same session (the cookie is replaced). */
export async function refreshSession(): Promise<void> {
  await apiFetch<unknown>('/auth/refresh', { method: 'POST' });
}

/** POST /auth/organizations: creates an organization with the user as Tenant Admin; the session does not move. */
export async function createOrganization(name: string): Promise<CreatedOrganizationDto> {
  return (await apiFetch<CreatedOrganizationDto>('/auth/organizations', {
      method: 'POST',
      body: { organizationName: name },
    })).data;
}

/** POST /auth/tenants/{id}/leave. Leaving the current tenant leaves the session with no current tenant. */
export async function leaveTenant(tenantId: string): Promise<LeaveTenantResultDto> {
  return (
    await apiFetch<LeaveTenantResultDto>(`/auth/tenants/${encodeURIComponent(tenantId)}/leave`, { method: 'POST' })
  ).data;
}

/** POST /auth/logout: clears the app's cookies and returns Keycloak's end-session address. */
export async function logout(): Promise<LogoutResultDto> {
  return (await apiFetch<LogoutResultDto>('/auth/logout', { method: 'POST' })).data;
}

/** GET /auth/host (GU-69 part 2): how to sign in on this host, before anyone is signed in. */
export interface HostSignInDto {
  /** The organization this host names, or null on the shared host. */
  organizationName: string | null;
  /** An enterprise organization's host: its own sign-in and invitations only (no sign-up, no System sign-in). */
  enterprise: boolean;
  /** Sign-in goes straight to the company's sign-in, so the password sign-in is the other way. */
  companySignIn: boolean;
}

export async function getHostSignIn(signal?: AbortSignal): Promise<HostSignInDto> {
  return (await apiFetch<HostSignInDto>('/auth/host', { signal, scope: null })).data;
}