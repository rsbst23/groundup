import type { ScopeItemDto, ScopeLevelDto } from '../../api/types';
import { childLevels } from '../scopes/scopeTree';

/** The "Defined in" column's help (GU-105, agreed with Rob). */
export const DEFINED_IN_HELP =
  'Where the role was created. Roles from scopes above can be given out here, but only edited where they were created.';

/** The "For" column's help. */
export const FOR_HELP =
  'Who can be given the role: people in this scope, or people in each scope of a level below it (defined once, given out in each).';

/**
 * Whether the Roles page offers the default role (GU-95): only at an organization. It is granted when someone signs in
 * and joins the organization; a project is never joined that way (GU-113).
 */
export function showsDefaultRole(levelKey: string): boolean {
  return levelKey === 'tenant';
}

/** What the "Defined in" and "For" texts need to know about a role or policy. */
interface Owned {
  isInherited?: boolean;
  ownerName?: string | null;
}

/** "here" for a role or policy owned at the current scope, else the owner's name. */
export function definedInText(item: Owned): string {
  return item.isInherited ? (item.ownerName ?? 'above') : 'here';
}

/** Why a role or policy defined above cannot be changed here (the tooltip of its disabled actions). */
export function inheritedReason(item: Owned): string | null {
  return item.isInherited ? `Defined in ${item.ownerName ?? 'a scope above'}. Change it there.` : null;
}

/** A level's name in lower case, for "Each project". */
function levelNoun(levels: readonly ScopeLevelDto[], key: string): string {
  return (levels.find((l) => l.key === key)?.name ?? key).toLowerCase();
}

/**
 * The "For" column: "People here" when the role is given at the current scope's level, else
 * "Each {level}" (a role defined here for every scope of a level below).
 */
export function forText(assignableLevelKey: string | null | undefined, currentLevelKey: string, levels: readonly ScopeLevelDto[]): string {
  if (!assignableLevelKey || assignableLevelKey === currentLevelKey) {
    return 'People here';
  }
  return `Each ${levelNoun(levels, assignableLevelKey)}`;
}

/** One answer to "Who is this role for?" in the create dialog. */
export interface RoleTargetChoice {
  levelKey: string;
  label: string;
}

/**
 * The create dialog's choices at the current scope: people in the scope itself, then people in each
 * scope of every other level below its level. A nested level (a child tenant) is not a separate
 * choice: a role for people here already counts in child tenants when the level inherits.
 */
export function roleTargetChoices(scope: ScopeItemDto, levels: readonly ScopeLevelDto[]): RoleTargetChoice[] {
  const below = childLevels(levels, scope.levelKey).filter((l) => l.key !== scope.levelKey);
  return [
    { levelKey: scope.levelKey, label: `People in ${scope.name}` },
    ...below.map((level) => ({
      levelKey: level.key,
      label: `People in each ${level.name.toLowerCase()} under ${scope.name} (define it once, give it out in every ${level.name.toLowerCase()})`,
    })),
  ];
}
