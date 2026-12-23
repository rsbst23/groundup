import { afterEach, describe, expect, it, vi } from 'vitest';
import { IssuePriority, IssueStatus, IssueType, listIssuesAcross, type IssueDto } from '../../api/issues';
import { jsonResponse, mockFetch } from '../../api/testing';
import { listSearchSchemaFor, toListSearch, toListState } from '../list/listSearch';
import { changesOf, defaultProjectId, formOf, isChanged, matchesTyped } from './issueForm';
import { issueInListHref, issuePageHref, splitIssueKey } from './issueKeys';
import {
  issuePriorityLabel,
  issuePriorityOptions,
  issueStatusLabel,
  issueStatusOptions,
  issueTypeLabel,
  issueTypeOptions,
} from './issueLabels';
import { issueListSearchSchema, withListView, withSelectedIssue } from './issueSearch';
import { myIssuesQueryOptions } from './issuesQuery';
import { myIssueFilters } from './myIssueFilters';

const issue: IssueDto = {
  id: 'i1',
  projectId: 'p1',
  number: 12,
  areaId: 'a1',
  areaName: 'Payments',
  key: 'WEB-12',
  projectName: 'Web',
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

describe('For you (GU-92D)', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('keeps the Project filter in the address and has no Assignee filter', () => {
    const search = listSearchSchemaFor(myIssueFilters).parse({ project: 'web', status: '0,1', assignee: 'me' });
    expect(search).toMatchObject({ project: 'web', status: '0,1' });
    expect(search).not.toHaveProperty('assignee');
    expect(toListState(search, myIssueFilters).filters).toEqual({ project: 'web', status: ['0', '1'] });
  });

  it('asks for the viewer’s issues with the view’s filters', async () => {
    const page = { items: [issue], pageNumber: 1, pageSize: 25, totalRecords: 1, totalPages: 1 };
    const mock = mockFetch({
      '/api/issues?pageNumber=1&pageSize=25&sortBy=projectName&containsFilters%5BprojectName%5D=web&multiValueFilters%5BassigneeId%5D=u1': [
        () => jsonResponse(200, { data: page, success: true, message: 'Success', statusCode: 200 }),
      ],
    });

    const result = await listIssuesAcross({ page: 1, sort: 'projectName', filters: { project: 'web' } }, 'u1', undefined, {
      filters: myIssueFilters,
      userId: 'u1',
    });

    expect(mock).toHaveBeenCalledOnce();
    expect(result.items).toEqual([issue]);
  });

  it('waits for the viewer before asking', () => {
    expect(myIssuesQueryOptions('org1', { page: 1 }, undefined).enabled).toBe(false);
    expect(myIssuesQueryOptions('org1', { page: 1 }, 'u1').enabled).toBe(true);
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
      areaId: 'a1',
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
    expect(isChanged({ ...form, areaId: null }, issue)).toBe(true);
    expect(isChanged({ ...form, storyPoints: '3' }, issue)).toBe(true);
    expect(isChanged({ ...form, title: '  Fix the login ', description: '  ' }, issue)).toBe(false);
    expect(isChanged({ ...form, estimateHours: '2.50' }, issue)).toBe(false);
  });

  it('sends empty fields as null and typed numbers as numbers', () => {
    const changes = changesOf({ ...formOf(issue), estimateHours: '', storyPoints: ' 5 ', dueDate: '', description: ' Steps ' });
    expect(changes).toMatchObject({ estimateHours: null, storyPoints: 5, dueDate: null, description: 'Steps' });
  });
});

describe('issue keys and addresses', () => {
  it('splits a key in any case into the project key and the number', () => {
    expect(splitIssueKey('web-12')).toEqual({ projectKey: 'WEB', number: 12 });
    expect(splitIssueKey(' AB1-7 ')).toEqual({ projectKey: 'AB1', number: 7 });
  });

  it.each(['WEB', 'WEB-0', 'W-1', '1WEB-1', 'WEB-12-3', ''])('is null for %s', (key) => {
    expect(splitIssueKey(key)).toBeNull();
  });

  const organization = [
    { levelKey: 'tenant', key: 'acme' },
    { levelKey: 'system', key: null },
  ];

  it('builds the full page and the list with the issue open', () => {
    expect(issuePageHref(organization, 'WEB-12')).toBe('/acme/browse/WEB-12');
    expect(issueInListHref('WEB', organization, 'WEB-12')).toBe('/acme/projects/WEB/issues?selectedIssue=WEB-12');
  });
});

describe('defaultProjectId', () => {
  const projects = [{ id: 'a' }, { id: 'b' }, { id: 'c' }];

  it('starts on the project it was opened for', () => {
    expect(defaultProjectId(projects, 'b', [{ id: 'c' }])).toBe('b');
  });

  it('else on the most recent project the person may still open', () => {
    expect(defaultProjectId(projects, null, [{ id: 'gone' }, { id: 'c' }, { id: 'a' }])).toBe('c');
    expect(defaultProjectId(projects, 'gone', [{ id: 'c' }])).toBe('c');
  });

  it('else on the first project, and on none without projects', () => {
    expect(defaultProjectId(projects, null, [])).toBe('a');
    expect(defaultProjectId([], 'a', [{ id: 'a' }])).toBeNull();
  });
});
describe('matchesTyped', () => {
  const dana = { userId: 'u1', displayName: 'Dana Founder' };

  it('matches a part of the name in any case, and an empty box', () => {
    expect(matchesTyped(dana, 'fOUN')).toBe(true);
    expect(matchesTyped(dana, '  ')).toBe(true);
  });

  it('does not match other text (the current assignee is not offered for it)', () => {
    expect(matchesTyped(dana, 'Eri')).toBe(false);
  });
});