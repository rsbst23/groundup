import { z } from 'zod';
import { listSearchSchemaFor, type ListSearch } from '../list/listSearch';
import { issueFilters } from './issueFilters';

/** `WEB-12` in any case: a project key (2 to 10 characters, starting with a letter), a dash and a number. */
export const ISSUE_KEY_PATTERN = /^[A-Za-z][A-Za-z0-9]{1,9}-[1-9][0-9]{0,8}$/;

/**
 * A project's issue list in the address (GU-92, D10): the list's view and `selectedIssue`, the issue open in the
 * section beside it (`?selectedIssue=WEB-12`), and its column filters (GU-92B, `issueFilters`). A value that is not a key
 * is dropped, so an old link still opens.
 */
export const issueListSearchSchema = listSearchSchemaFor(issueFilters).extend({
  selectedIssue: z
    .preprocess((value) => (typeof value === 'string' ? value.trim().toUpperCase() : value), z.string().regex(ISSUE_KEY_PATTERN).optional())
    .catch(undefined),
});

export type IssueListSearch = z.infer<typeof issueListSearchSchema>;

/** The search params with another list view, keeping the open issue. */
export function withListView(search: IssueListSearch, view: ListSearch): IssueListSearch {
  return { ...view, selectedIssue: search.selectedIssue };
}

/** The search params with `key` open (or none), keeping the list's view. */
export function withSelectedIssue(search: IssueListSearch, key: string | undefined): IssueListSearch {
  return { ...search, selectedIssue: key };
}
