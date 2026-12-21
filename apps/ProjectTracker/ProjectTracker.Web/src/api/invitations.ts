import { apiFetch } from './client';
import type { ListState } from '../features/list/listSearch';
import { invitationFilters } from '../features/invitations/invitationFilters';
import { listPath, PAGE_SIZE, type PaginatedData } from './paging';
import { segment } from './query';
import type { CreateInvitationsRequest, InvitationBatchItemDto, InvitationDto, SentInvitationDto } from './types';

/**
 * GET /api/invitations: the current tenant's invitations (newest first unless sorted). Sort: email,
 * roleName, status, expiresAt, createdAt; filter: status (as shown, several: the Status column, GU-92B); search: email. Needs auth.invitations.read.
 */
export async function listInvitations(state: ListState, signal?: AbortSignal): Promise<PaginatedData<InvitationDto>> {
  return (await apiFetch<PaginatedData<InvitationDto>>(listPath('/api/invitations', state, PAGE_SIZE, { filters: invitationFilters }), { signal })).data;
}

/**
 * POST /api/invitations/bulk (GU-69 part 2): an invitation for each email, each emailed its link (never returned), and
 * one result per email (duplicates count once). A refusal for every email (the role, the link setting) is an error.
 */
export async function createInvitations(request: CreateInvitationsRequest): Promise<InvitationBatchItemDto[]> {
  return (await apiFetch<InvitationBatchItemDto[]>('/api/invitations/bulk', { method: 'POST', body: request })).data;
}

/** POST /api/invitations/{id}/resend: a new link (the old one stops working, the new one returned once) and a new expiry. */
export async function resendInvitation(id: string): Promise<SentInvitationDto> {
  return (await apiFetch<SentInvitationDto>(`/api/invitations/${segment(id)}/resend`, { method: 'POST' })).data;
}

/** POST /api/invitations/{id}/revoke: the link stops working and the waiting membership is removed. */
export async function revokeInvitation(id: string): Promise<void> {
  await apiFetch<unknown>(`/api/invitations/${segment(id)}/revoke`, { method: 'POST' });
}
