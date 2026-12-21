import { z } from 'zod';
import { EffectiveDecision, EffectiveReason } from '../../api/labels';
import type { MemberPermissionsState } from '../../api/members';
import { PermissionEffect, type EffectivePermissionDto, type PermissionSourceDto } from '../../api/types';
import { listSearchSchemaFor, toListSearch, toListState, type ListSearch } from '../list/listSearch';
import { memberFilters, memberPermissionFilters } from './memberFilters';

/** The permissions table's view: the list view with the Effect column's filter (`status`, GU-92B) plus a module (GU-103). */
export const memberPermissionsViewSchema = listSearchSchemaFor(memberPermissionFilters).extend({
  module: z.string().trim().min(1).max(100).optional().catch(undefined),
});

/**
 * The member permissions page's search params: the members list's view (for **‹ Members**) plus the
 * table's view under `permissions`. The router writes the nested view as JSON; an invalid one is dropped.
 */
export const memberPermissionsSearchSchema = listSearchSchemaFor(memberFilters).extend({
  permissions: memberPermissionsViewSchema.optional().catch(undefined),
  /** The scope explained, `{levelKey}:{scopeId}` (GU-105): the current scope when left out, else one below it. */
  at: z.string().regex(/^[a-z][a-z0-9-]*:[0-9a-fA-F-]{36}$/).optional().catch(undefined),
});

/** The `at` search param as a target, or undefined for the current scope. */
export function parseAt(at: string | undefined): { levelKey: string; scopeId: string } | undefined {
  if (!at) {
    return undefined;
  }
  const index = at.indexOf(':');
  return { levelKey: at.slice(0, index), scopeId: at.slice(index + 1) };
}

export type MemberPermissionsSearch = z.infer<typeof memberPermissionsSearchSchema>;

/** The members list's view, with its column filters, for the back link. */
export function membersListSearch(search: MemberPermissionsSearch): ListSearch {
  return toListSearch(toListState(search, memberFilters), memberFilters);
}

/** The table's view with defaults. */
export function toMemberPermissionsState(search: z.infer<typeof memberPermissionsViewSchema> | undefined): MemberPermissionsState {
  return { ...toListState(search ?? {}, memberPermissionFilters), module: search?.module };
}

/** The table's view as search params (defaults left out). */
export function toMemberPermissionsSearch(state: MemberPermissionsState): z.infer<typeof memberPermissionsViewSchema> {
  return { ...toListSearch(state, memberPermissionFilters), module: state.module || undefined } as z.infer<typeof memberPermissionsViewSchema>;
}

/** One source as a sentence: "Denied by policy No settings (role Auditor, Acme West)". */
export function sourceText(source: PermissionSourceDto): string {
  if (source.policyName === null) {
    return `${source.roleName ?? 'Admin'} of ${source.tenantName}`;
  }
  const verb = source.effect === PermissionEffect.Deny ? 'Denied' : 'Allowed';
  // GU-116: a role held as a member of the scope above, through this scope's implicit role
  const role = source.implicitFromName ? `${source.roleName} as a member of ${source.implicitFromName}` : source.roleName;
  const text = `${verb} by policy ${source.policyName} (role ${role}, ${source.tenantName})`;
  return source.applies ? text : `${text}, not counted: an Admin there`;
}

/** Why a row has its outcome: one line per source, or a single line when there are none. */
export function whyLines(row: EffectivePermissionDto): string[] {
  if (row.reason === EffectiveReason.SuperAdmin) {
    return ['System Admin: allowed everything'];
  }
  if (row.sources.length === 0) {
    return [row.effect === EffectiveDecision.NotGranted ? 'No policy allows it' : ''];
  }
  return row.sources.map(sourceText);
}
