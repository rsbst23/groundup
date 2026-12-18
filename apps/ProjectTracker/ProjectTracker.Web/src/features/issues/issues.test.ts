import { describe, expect, it } from 'vitest';
import { IssuePriority, IssueStatus, IssueType, type IssueDto } from '../../api/issues';
import { toListSearch, toListState } from '../list/listSearch';
import { changesOf, formOf, isChanged } from './issueForm';
import {
  issuePriorityLabel,
  issuePriorityOptions,
  issueStatusLabel,
  issueStatusOptions,
  issueTypeLabel,
  issueTypeOptions,
} from './issueLabels';
import { issueListSearchSchema, withListView, withSelectedIssue } from './issueSearch';

const issue: IssueDto = {
  id: 'i1',
  projectId: 'p1',
  number: 12,
  key: 'WEB-12',
  title: 'Fix the login',
  description: null,
  type: IssueType.Bug,
  status: IssueStatus.InProgress,
  priority: IssuePriority.High,
  assigneeId: 'u1',
  assigneeName: 'Ada',
  reporterId: 'u2',
  reporterName: 'Rob',
  estimateHours: 2.5,
  storyPoints: null,
  dueDate: '2027-01-31',
  isFlagged: false,
  createdAt: '2026-12-18T10:00:00Z',
  updatedAt: null,
};

describe('issue labels', () => {
  it('names every value the API sends, in its order', () => {
    expect(issueTypeOptions.map((o) => o.label)).toEqual(['Task', 'Bug', 'Story', 'Epic']);
    expect(issueStatusOptions.map((o) => o.label)).toEqual(['To Do', 'In Progress', 'Done']);
    expect(issuePriorityOptions.map((o) => [o.value, o.label])).toEqual([
      [0, 'Highest'],
      [1, 'High'],
      [2, 'Medium'],
      [3, 'Low'],
      [4, 'Lowest'],
    ]);
  });

  it('shows a value added to the API later as unknown', () => {
    expect(issueTypeLabel(9)).toBe('Unknown (9)');
    expect(issueStatusLabel(9)).toBe('Unknown (9)');
    expect(issuePriorityLabel(9)).toBe('Unknown (9)');
  });
});

describe('issueListSearchSchema', () => {
  it('keeps the open issue in upper case with the list view', () => {
    expect(issueListSearchSchema.parse({ page: '2', sort: 'key desc', status: '1', selectedIssue: 'web-12' })).toEqual({
      page: 2,
      sort: 'key desc',
      status: 1,
      selectedIssue: 'WEB-12',
    });
  });

  it.each(['WEB', 'WEB-0', '12', 'W-1', 'WEB-12; drop', 42])('drops a selected issue that is not a key: %s', (value) => {
    expect(issueListSearchSchema.parse({ selectedIssue: value }).selectedIssue).toBeUndefined();
  });

  it('a list change keeps the open issue, and opening one keeps the list view', () => {
    const search = issueListSearchSchema.parse({ page: 3, q: 'login', selectedIssue: 'WEB-12' });
    const sorted = withListView(search, toListSearch({ ...toListState(search), sort: 'title', page: 1 }));
    expect(sorted).toEqual({ page: undefined, sort: 'title', q: 'login', status: undefined, selectedIssue: 'WEB-12' });
    expect(withSelectedIssue(sorted, 'WEB-3')).toEqual({ ...sorted, selectedIssue: 'WEB-3' });
    expect(withSelectedIssue(sorted, undefined).selectedIssue).toBeUndefined();
  });
});

describe('the issue form', () => {
  it('is unchanged for the stored issue, and sends every field as stored', () => {
    const form = formOf(issue);
    expect(isChanged(form, issue)).toBe(false);
    expect(changesOf(form)).toEqual({
      title: 'Fix the login',
      description: null,
      type: IssueType.Bug,
      status: IssueStatus.InProgress,
      priority: IssuePriority.High,
      assigneeId: 'u1',
      estimateHours: 2.5,
      storyPoints: null,
      dueDate: '2027-01-31',
      isFlagged: false,
    });
  });

  it('counts a field change, but not added spaces', () => {
    const form = formOf(issue);
    expect(isChanged({ ...form, status: IssueStatus.Done }, issue)).toBe(true);
    expect(isChanged({ ...form, assignee: null }, issue)).toBe(true);
    expect(isChanged({ ...form, storyPoints: '3' }, issue)).toBe(true);
    expect(isChanged({ ...form, title: '  Fix the login ', description: '  ' }, issue)).toBe(false);
    expect(isChanged({ ...form, estimateHours: '2.50' }, issue)).toBe(false);
  });

  it('sends empty fields as null and typed numbers as numbers', () => {
    const changes = changesOf({ ...formOf(issue), estimateHours: '', storyPoints: ' 5 ', dueDate: '', description: ' Steps ' });
    expect(changes).toMatchObject({ estimateHours: null, storyPoints: 5, dueDate: null, description: 'Steps' });
  });
});
