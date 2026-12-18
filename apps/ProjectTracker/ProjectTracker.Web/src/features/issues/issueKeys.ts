import { PROJECT_LEVEL, scopeHref, type AddressableScope } from '../../routing/addresses';
import { ISSUE_KEY_PATTERN } from './issueSearch';

/** `web-12` → `{ projectKey: 'WEB', number: 12 }`; null for anything that is not an issue key. */
export function splitIssueKey(key: string): { projectKey: string; number: number } | null {
  const trimmed = key.trim();
  if (!ISSUE_KEY_PATTERN.test(trimmed)) {
    return null;
  }
  const dash = trimmed.lastIndexOf('-');
  return { projectKey: trimmed.slice(0, dash).toUpperCase(), number: Number(trimmed.slice(dash + 1)) };
}

/** The issue's own page (D10): `/{slug}/browse/WEB-12`. `organization` is the organization's scope and the scopes above it. */
export function issuePageHref(organization: readonly AddressableScope[], key: string): string | null {
  const [scope, ...chain] = organization;
  return scope ? scopeHref(scope, chain, `browse/${key}`) : null;
}

/** A project's issue list with `key` open beside it: `/{slug}/projects/WEB/issues?selectedIssue=WEB-12`. */
export function issueInListHref(projectKey: string, organization: readonly AddressableScope[], key: string): string | null {
  const list = scopeHref({ levelKey: PROJECT_LEVEL, key: projectKey }, organization, 'issues');
  return list ? `${list}?selectedIssue=${encodeURIComponent(key)}` : null;
}
