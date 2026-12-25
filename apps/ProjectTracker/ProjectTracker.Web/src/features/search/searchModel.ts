import type { ResolvedScopeDto } from '../../api/types';
import { PROJECT_LEVEL, scopeHref } from '../../routing/addresses';
import type { SearchPage } from './searchPages';
import { SEARCH_LIMIT } from './searchConstants';

/** One row of the panel: what it shows and where it goes. Every row has an `id` (the option's id) and an `href`. */
export type SearchRow =
  | { kind: 'issue'; id: string; href: string; key: string; title: string; projectName: string }
  | { kind: 'project'; id: string; href: string; key: string; name: string }
  | { kind: 'page'; id: string; href: string; label: string; area: string; page: SearchPage }
  | { kind: 'all-issues'; id: 'all-issues'; href: string }
  | { kind: 'all-projects'; id: 'all-projects'; href: string };

export type SearchGroupTitle = 'Recent' | 'Issues' | 'Projects' | 'Pages';

export interface SearchGroup {
  title: SearchGroupTitle;
  rows: SearchRow[];
}

/** A project as a row needs it. */
export interface ProjectRowInput {
  id: string;
  key: string;
  name: string;
  href: string;
}

/** An issue as a row needs it. */
export interface IssueRowInput {
  key: string;
  title: string;
  projectName: string;
  href: string;
}

/** A page of results: what to show and how many there are in all (for the View all row). */
export interface ResultsInput<T> {
  items: readonly T[];
  total: number;
}

/** A recent project or issue (GU-122), with when it was opened (ms since 1970). */
export type RecentRowInput = ({ kind: 'project' } & ProjectRowInput & { viewedAt: number }) | ({ kind: 'issue' } & IssueRowInput & { viewedAt: number });

export interface BuildInput {
  /** The text, trimmed. Empty: the panel shows Recent and Pages (Requirement 2). */
  text: string;
  /** The recent projects and issues (GU-122), in any order: the group shows the newest 5 of both. */
  recent: readonly RecentRowInput[];
  /** The pages to show (before typing the common ones, after typing the ones the text finds). */
  pages: readonly SearchPage[];
  /** The projects the text finds; null while not asked or not answered (the group is left out). */
  projects: ResultsInput<ProjectRowInput> | null;
  /** The issues the text finds; null where issues are not searched (the group is left out). */
  issues: ResultsInput<IssueRowInput> | null;
  /** Where View all goes; null leaves the row out. */
  allIssuesHref: string | null;
  allProjectsHref: string | null;
}

function projectRow(project: ProjectRowInput): SearchRow {
  return { kind: 'project', id: `project:${project.id}`, href: project.href, key: project.key, name: project.name };
}

function issueRow(issue: IssueRowInput): SearchRow {
  return { kind: 'issue', id: `issue:${issue.key}`, href: issue.href, key: issue.key, title: issue.title, projectName: issue.projectName };
}

/** The Recent group's rows: both kinds, newest first, 5 in all. */
function recentRows(recent: readonly RecentRowInput[]): SearchRow[] {
  return [...recent]
    .sort((a, b) => b.viewedAt - a.viewedAt)
    .slice(0, SEARCH_LIMIT)
    .map((entry) => (entry.kind === 'issue' ? issueRow(entry) : projectRow(entry)));
}

function pageRows(pages: readonly SearchPage[]): SearchRow[] {
  return pages.slice(0, SEARCH_LIMIT).map((page) => ({ kind: 'page', id: `page:${page.href}`, href: page.href, label: page.label, area: page.area, page }));
}

/**
 * The panel's groups in order, with no empty group (Requirements 2 and 3). Before typing: Recent, Pages. After: Issues
 * (key, title, project), Projects, Pages; a group holds up to {@link SEARCH_LIMIT} rows, then its View all row when
 * there are more.
 */
export function buildGroups(input: BuildInput): SearchGroup[] {
  const groups: SearchGroup[] = [];
  const add = (title: SearchGroupTitle, rows: SearchRow[]) => {
    if (rows.length > 0) {
      groups.push({ title, rows });
    }
  };
  if (input.text === '') {
    add('Recent', recentRows(input.recent));
    add('Pages', pageRows(input.pages));
    return groups;
  }
  if (input.issues) {
    const rows: SearchRow[] = input.issues.items
      .slice(0, SEARCH_LIMIT)
      .map(issueRow);
    if (rows.length > 0 && input.issues.total > SEARCH_LIMIT && input.allIssuesHref) {
      rows.push({ kind: 'all-issues', id: 'all-issues', href: input.allIssuesHref });
    }
    add('Issues', rows);
  }
  if (input.projects) {
    const rows = input.projects.items.slice(0, SEARCH_LIMIT).map(projectRow);
    if (rows.length > 0 && input.projects.total > SEARCH_LIMIT && input.allProjectsHref) {
      rows.push({ kind: 'all-projects', id: 'all-projects', href: input.allProjectsHref });
    }
    add('Projects', rows);
  }
  add('Pages', pageRows(input.pages));
  return groups;
}

/** Every row of every group in order: what the arrow keys walk. */
export function flatRows(groups: readonly SearchGroup[]): SearchRow[] {
  return groups.flatMap((group) => group.rows);
}

export type HighlightKey = 'ArrowDown' | 'ArrowUp' | 'Home' | 'End';

/** The highlighted row's index after a key (Requirement 4.1): wraps at both ends; -1 when there are no rows. */
export function moveHighlight(count: number, current: number, key: HighlightKey): number {
  if (count <= 0) {
    return -1;
  }
  switch (key) {
    case 'Home':
      return 0;
    case 'End':
      return count - 1;
    case 'ArrowDown':
      return current < 0 || current >= count - 1 ? 0 : current + 1;
    case 'ArrowUp':
      return current <= 0 ? count - 1 : current - 1;
  }
}

/** A part of a row's text: `match` parts are shown heavier (the words the person typed). */
export interface TextPart {
  text: string;
  match: boolean;
}

function escapeRegExp(text: string): string {
  return text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
}

/** `text` split into the parts that match a word of `query` (case-insensitive) and the rest. Plain data, never HTML. */
export function matchParts(text: string, query: string): TextPart[] {
  if (text === '') {
    return [];
  }
  const wanted = [...new Set(query.toLowerCase().split(/\s+/).filter((word) => word !== ''))].sort((a, b) => b.length - a.length);
  if (wanted.length === 0) {
    return [{ text, match: false }];
  }
  const pattern = new RegExp(wanted.map(escapeRegExp).join('|'), 'gi');
  const parts: TextPart[] = [];
  let last = 0;
  for (const found of text.matchAll(pattern)) {
    const start = found.index;
    if (start > last) {
      parts.push({ text: text.slice(last, start), match: false });
    }
    parts.push({ text: found[0], match: true });
    last = start + found[0].length;
  }
  if (last < text.length) {
    parts.push({ text: text.slice(last), match: false });
  }
  return parts.length > 0 ? parts : [{ text, match: false }];
}

/** `?q=` and the text, for an address that takes the list's search text. */
function withText(href: string, text: string): string {
  return `${href}?q=${encodeURIComponent(text)}`;
}

/**
 * Where Enter goes with no row to open, and where View all issues goes (Requirement 5.3): inside a project (also on its
 * settings pages and an issue's page) that project's issues with the text; elsewhere in an organization the Search
 * results page. Null for an empty text, or when there is nowhere to go.
 */
export function fallbackHref(text: string, organization: ResolvedScopeDto | null, project: ResolvedScopeDto | null): string | null {
  const trimmed = text.trim();
  if (trimmed === '') {
    return null;
  }
  if (project) {
    const issues = scopeHref(project.scope, project.chain, 'issues');
    return issues ? withText(issues, trimmed) : null;
  }
  const search = organization ? scopeHref(organization.scope, organization.chain, 'search') : null;
  return search ? withText(search, trimmed) : null;
}

/** View all projects: the organization's Projects page with the text. */
export function allProjectsHref(text: string, organization: ResolvedScopeDto | null): string | null {
  const trimmed = text.trim();
  const projects = organization && trimmed !== '' ? scopeHref(organization.scope, organization.chain, 'projects') : null;
  return projects ? withText(projects, trimmed) : null;
}

/** A project's Issues page, as the sidebar links it. */
export function projectIssuesHref(projectKey: string, organization: ResolvedScopeDto): string | null {
  return scopeHref({ levelKey: PROJECT_LEVEL, key: projectKey }, [organization.scope, ...organization.chain], 'issues');
}
