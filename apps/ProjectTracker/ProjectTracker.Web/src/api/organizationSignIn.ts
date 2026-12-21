import { apiFetch } from './client';

/** Who may join an enterprise organization at their first sign-in (GU-69 part 2). */
export const JoinPolicy = { Open: 0, PreRegisteredOnly: 1 } as const;

/** GET /api/organizations/sign-in: how people sign in to the current enterprise organization. */
export interface OrganizationSignInDto {
  joinPolicy: number;
  /** The company's identity provider as its alias in Keycloak; null: the realm's own sign-in page. */
  identityProviderAlias: string | null;
  /** The realm's console, where its Tenant Admins connect the company's identity provider. */
  consoleUrl: string | null;
}

export async function getOrganizationSignIn(signal?: AbortSignal): Promise<OrganizationSignInDto> {
  return (await apiFetch<OrganizationSignInDto>('/api/organizations/sign-in', { signal })).data;
}

/** PUT /api/organizations/sign-in: 400 with a field error for an alias Keycloak would not accept. */
export async function updateOrganizationSignIn(update: { joinPolicy: number; identityProviderAlias: string | null }): Promise<OrganizationSignInDto> {
  return (await apiFetch<OrganizationSignInDto>('/api/organizations/sign-in', { method: 'PUT', body: update })).data;
}

/** The join policy in words, for the page. */
export function joinPolicyLabel(policy: number): string {
  return policy === JoinPolicy.PreRegisteredOnly ? 'Invited people only' : 'Anyone the company sign-in lets in';
}
