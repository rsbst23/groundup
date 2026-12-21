import { JoinLinkStatus, joinLinkStatusLabel } from '../../api/labels';
import type { ListFilter } from '../list/listFilters';

const options = (values: Record<string, number>, label: (value: number) => string) =>
  Object.values(values).map((value) => ({ value: String(value), label: label(value) }));

/** The join links list's column filters (GU-92B): its status, several at once (Expired and Used up as shown). */
export const joinLinkFilters = [
  { kind: 'values', param: 'status', field: 'status', label: 'Status', options: options(JoinLinkStatus, joinLinkStatusLabel) },
] as const satisfies readonly ListFilter[];