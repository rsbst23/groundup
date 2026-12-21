import { EffectiveDecision, effectiveDecisionLabel, MembershipStatus, membershipStatusLabel } from '../../api/labels';
import type { ListFilter } from '../list/listFilters';

/** The statuses a members list shows: Active and Pending (an Inactive member is not listed). */
const memberStatuses = [MembershipStatus.Active, MembershipStatus.Pending].map((value) => ({ value: String(value), label: membershipStatusLabel(value) }));

/**
 * A members list's column filters (GU-92B): Name and Email filter through the nested `User.DisplayName` and
 * `User.Email` in the API, and Status takes several values. The organization's and a project's Members pages and a
 * role's members section use them.
 */
export const memberFilters = [
  { kind: 'contains', param: 'name', field: 'displayName', label: 'Name' },
  { kind: 'contains', param: 'email', field: 'email', label: 'Email' },
  { kind: 'values', param: 'status', field: 'status', label: 'Status', options: memberStatuses },
] as const satisfies readonly ListFilter[];

/** A member's permissions table's filters (GU-92B): the Effect, several at once; `status` in the address, as before. */
export const memberPermissionFilters = [
  {
    kind: 'values',
    param: 'status',
    field: 'effect',
    label: 'Effect',
    options: [EffectiveDecision.Allowed, EffectiveDecision.Denied, EffectiveDecision.NotGranted].map((value) => ({
      value: String(value),
      label: effectiveDecisionLabel(value),
    })),
  },
] as const satisfies readonly ListFilter[];