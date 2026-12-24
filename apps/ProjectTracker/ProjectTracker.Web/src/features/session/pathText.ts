import { sessionPath } from '../scopes/scopeTree';

/** A scope as its path, for example `Acme › Case 1042`. */
export function pathText(scope: Parameters<typeof sessionPath>[0]): string {
  return sessionPath(scope)
    .map((part) => part.name)
    .join(' › ');
}
