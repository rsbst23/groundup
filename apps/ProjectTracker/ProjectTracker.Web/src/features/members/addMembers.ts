import type { AddableMemberDto, AddMemberOutcomeDto, ScopeItemDto, ScopeLevelDto } from '../../api/types';
import { MembershipRule } from '../../api/types';

/** The people of a bulk add that did not fully work: not added, or added without the role. */
export function failedOutcomes(outcomes: readonly AddMemberOutcomeDto[]): AddMemberOutcomeDto[] {
  return outcomes.filter((o) => !o.added || o.roleGiven === false);
}

/** "2 added. 1 could not be added; 1 did not get the role." */
export function addOutcomeSummary(outcomes: readonly AddMemberOutcomeDto[]): string {
  const added = outcomes.filter((o) => o.added).length;
  const notAdded = outcomes.length - added;
  const noRole = outcomes.filter((o) => o.added && o.roleGiven === false).length;
  const parts = [`${added} added.`];
  if (notAdded > 0) {
    parts.push(`${notAdded} could not be added${noRole > 0 ? ';' : '.'}`);
  }
  if (noRole > 0) {
    parts.push(`${noRole} did not get the role.`);
  }
  return parts.join(' ');
}

/** Selects (or clears) every person of the page, keeping the people picked on other pages. */
export function toggleAll(
  picked: ReadonlyMap<string, AddableMemberDto>,
  page: readonly AddableMemberDto[],
  select: boolean,
): Map<string, AddableMemberDto> {
  const next = new Map(picked);
  for (const candidate of page) {
    if (select) {
      next.set(candidate.userId, candidate);
    } else {
      next.delete(candidate.userId);
    }
  }
  return next;
}

/** "A, B and C" */
function joinNames(names: string[]): string {
  return names.length <= 1 ? (names[0] ?? '') : `${names.slice(0, -1).join(', ')} and ${names[names.length - 1]}`;
}

/** Whether people can be added at the scope, and where they come from (GU-105 task 13). */
export interface AddHere {
  /** Null when adding is possible; else why not. */
  blocked: string | null;
  /** The scopes whose members can be added, for the dialog's hint. */
  sourceText: string;
}

/**
 * Adding needs a scope below a top-level one (organizations are joined by invitation or join link,
 * System members are added on their own page) and a level whose rule allows a direct add. Under
 * Parent the people come from the scope directly above; under AnyAncestor from any scope above.
 */
export function addHere(scope: ScopeItemDto & { chain: ScopeItemDto[] }, levels: readonly ScopeLevelDto[]): AddHere {
  const parent = scope.chain[0];
  if (scope.levelKey === 'system') {
    return { blocked: 'System members are added on the System members page.', sourceText: '' };
  }
  if (!parent || parent.levelKey === 'system') {
    return { blocked: 'People join an organization through an invitation or a join link.', sourceText: '' };
  }
  const rule = levels.find((l) => l.key === scope.levelKey)?.membershipRule ?? MembershipRule.AnyAncestor;
  if (rule === MembershipRule.None) {
    return { blocked: `People join ${scope.name} by invitation.`, sourceText: '' };
  }
  const sources = rule === MembershipRule.Parent ? [parent] : scope.chain;
  return { blocked: null, sourceText: joinNames(sources.map((s) => s.name)) };
}
