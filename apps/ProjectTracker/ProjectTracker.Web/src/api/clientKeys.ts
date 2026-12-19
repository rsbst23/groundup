import { apiFetch } from './client';

/** A public key as a JWK; never private members. */
export interface PublicJwkDto {
  kty: string;
  kid: string | null;
  alg: string;
  crv?: string | null;
  x?: string | null;
  y?: string | null;
  n?: string | null;
  e?: string | null;
}

/**
 * A key the API signs in to the identity provider with (GU-143). `purpose` is a ClientKeyPurpose, `status` a
 * ClientKeyStatus, `origin` a ClientKeyOrigin (api/labels).
 */
export interface ClientKeyDto {
  kid: string;
  purpose: number;
  /** Where the private key is held: `database`, or a key service. */
  provider: string;
  algorithm: string;
  status: number;
  origin: number;
  createdAt: string;
  activatedAt: string | null;
  retiringAt: string | null;
  retiredAt: string | null;
  rotationDueAt: string;
  /** An Active key GroundUp does not replace itself (imported, or the provisioning client's) near or past its date. */
  needsReplacement: boolean;
  /** GroundUp no longer holds the private key. */
  privateKeyErased: boolean;
  publicJwk: PublicJwkDto;
}

/** GET /api/system/client-keys. */
export interface ClientKeysOverviewDto {
  /** Newest first, Retired keys included. */
  keys: ClientKeyDto[];
  /** A New key exists: Rotate now and Import are refused until it is Active. */
  rotationInProgress: boolean;
  lastVerifiedAt: string | null;
  targetsBehind: number | null;
  warningDays: number;
}

const BASE = '/api/system/client-keys';

/** Every key and how the rotation stands (System Admins). */
export async function getClientKeys(signal?: AbortSignal): Promise<ClientKeysOverviewDto> {
  return (await apiFetch<ClientKeysOverviewDto>(BASE, { signal })).data;
}

/**
 * Rotates the key now. With `immediately` the old key is removed from every client at once (a compromised key). 409
 * CONFLICT while a rotation is in progress or before the identity provider is set up.
 */
export async function rotateClientKeys(immediately: boolean): Promise<ClientKeysOverviewDto> {
  return (await apiFetch<ClientKeysOverviewDto>(`${BASE}/rotate`, { method: 'POST', body: { immediately } })).data;
}

/**
 * Replaces the key with one the deployment supplies (PEM PRIVATE KEY, PKCS#8, P-256 or RSA 3072+). 400
 * CLIENT_KEY_INVALID with the reason; 409 CONFLICT while a rotation is in progress.
 */
export async function importClientKey(privateKeyPem: string): Promise<ClientKeysOverviewDto> {
  return (await apiFetch<ClientKeysOverviewDto>(`${BASE}/import`, { method: 'POST', body: { privateKeyPem } })).data;
}

/** What a repair of the Keycloak clients asks for. The credentials are used for the request only. */
export interface RepairClientKeysRequest {
  masterAdminUsername: string;
  masterAdminPassword: string;
  /** Gives the provisioning client a new key. */
  replaceProvisioningKey: boolean;
  /** With replaceProvisioningKey, removes the old provisioning key at once. */
  immediately: boolean;
}

/**
 * Repairs the Keycloak clients with a Keycloak master admin's sign-in (what the setup step keycloak-bootstrap does,
 * after setup): every client gets the current keys, and on request the provisioning client a new key. 400
 * keycloak_credentials_rejected for wrong credentials.
 */
export async function repairClientKeys(request: RepairClientKeysRequest): Promise<ClientKeysOverviewDto> {
  return (await apiFetch<ClientKeysOverviewDto>(`${BASE}/repair`, { method: 'POST', body: request })).data;
}
