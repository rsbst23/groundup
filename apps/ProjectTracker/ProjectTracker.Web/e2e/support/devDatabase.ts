import { execFileSync } from 'node:child_process';

/**
 * The dev stack's Postgres, through `docker exec` (docker-compose.yml's container and login). Only for
 * cleaning up what a spec made that the API cannot remove yet: an enterprise organization, until
 * offboarding (GU-126) exists.
 */
const CONTAINER = process.env.E2E_POSTGRES_CONTAINER ?? 'project-tracker-postgres-1';
const USER = process.env.E2E_POSTGRES_USER ?? 'project_tracker';
const DATABASE = process.env.E2E_POSTGRES_DB ?? 'project_tracker';

const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

/**
 * Soft-deletes an enterprise organization the spec created, as the app's soft delete would: it stops counting
 * toward auth.enterprise.max-organizations and leaves every list, while its rows stay for a look afterwards.
 */
export function softDeleteEnterpriseTenant(tenantId: string): void {
  if (!GUID.test(tenantId)) {
    throw new Error(`Not a tenant id: ${tenantId}`);
  }
  const sql = `UPDATE "AuthTenants" SET "IsDeleted" = true, "DeletedAt" = now(), "DeletedBy" = 'e2e', "IsActive" = false
    WHERE "Id" = '${tenantId}' AND "TenantType" = 1;`;
  execFileSync('docker', ['exec', '-i', CONTAINER, 'psql', '-U', USER, '-d', DATABASE, '-v', 'ON_ERROR_STOP=1', '-q'], { input: sql });
}
