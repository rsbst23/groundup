/** A test person: a Keycloak account and, after the first sign-in, a GroundUp user. */
export interface TestUser {
  first: string;
  last: string;
  email: string;
  password: string;
}

/** This run's id, in every email and name the run creates, so runs do not collide. */
export const runId = new Date().toISOString().replace(/\D/g, '').slice(2, 14);

/** A new person for this run, for example `e2e-alice-251208153012@example.com`. */
export function newUser(first: string): TestUser {
  return { first, last: 'E2E', email: `e2e-${first.toLowerCase()}-${runId}@example.com`, password: 'Test123!Test' };
}

/** Sam, the first admin the setup wizard creates (scripts/dev-setup.ps1): a System Admin. */
export const sam: TestUser = { first: 'Sam', last: 'Admin', email: 'robertsbeck1979+admin@gmail.com', password: 'Admin123!Admin' };
