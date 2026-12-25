import { isRedirect } from '@tanstack/react-router';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { clearCsrfToken } from '../api/csrf';
import { emptyResponse, jsonResponse, mockFetch } from '../api/testing';
import type { MeDto } from '../api/types';
import { queryClient } from '../queryClient';
import { requireSession } from './requireSession';

beforeEach(() => {
  queryClient.clear();
  clearCsrfToken();
});
afterEach(() => vi.unstubAllGlobals());

// Only the fields these tests read
const me = { userId: 'u1', email: 'alice@example.com', displayName: 'Alice', tenantId: 't1' } as unknown as MeDto;

describe('requireSession', () => {
  it('gives the session when signed in', async () => {
    mockFetch({ '/auth/me': [() => jsonResponse(200, me)] });

    await expect(requireSession(queryClient, { href: '/acme/for-you' })).resolves.toEqual(me);
  });

  it('sends a signed-out person to the sign-in page, which starts at once and comes back', async () => {
    mockFetch({ '/auth/me': [() => emptyResponse(401)] });

    const thrown: unknown = await requireSession(queryClient, { href: '/acme/projects/WEB?tab=2' }).catch((e: unknown) => e);

    expect(isRedirect(thrown)).toBe(true);
    expect(isRedirect(thrown) && thrown.options.href).toBe('/sign-in?next=%2Facme%2Fprojects%2FWEB%3Ftab%3D2&go=true');
  });

  it("asks for a System Admin's sign-in on System's pages", async () => {
    mockFetch({ '/auth/me': [() => emptyResponse(401)] });

    const thrown: unknown = await requireSession(queryClient, { href: '/system/admin/members' }, { system: true }).catch((e: unknown) => e);

    expect(isRedirect(thrown) && thrown.options.href).toBe('/sign-in?next=%2Fsystem%2Fadmin%2Fmembers&go=true&system=true');
  });
});
