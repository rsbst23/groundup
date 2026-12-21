import { InvitationStatus, invitationStatusLabel } from '../../api/labels';
import type { ListFilter } from '../list/listFilters';

const options = (values: Record<string, number>, label: (value: number) => string) =>
  Object.values(values).map((value) => ({ value: String(value), label: label(value) }));

/** The invitations list's column filters (GU-92B): its status, several at once (the status shown, Expired included). */
export const invitationFilters = [
  { kind: 'values', param: 'status', field: 'status', label: 'Status', options: options(InvitationStatus, invitationStatusLabel) },
] as const satisfies readonly ListFilter[];