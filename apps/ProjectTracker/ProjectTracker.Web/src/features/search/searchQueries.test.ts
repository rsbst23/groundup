import { afterEach, describe, expect, it, vi } from 'vitest';
import { searchIssues } from '../../api/issues';
import { jsonResponse, mockFetch } from '../../api/testing';
import { QUICK_SEARCH_DEBOUNCE_MS, SEARCH_LIMIT } from './searchConstants';
import { issueSearchQueryOptions, projectSearchQueryOptions, searchDelay } from './searchQueries';

describe('how long quick search waits (Q4)', () => {
  it('is 250 ms for text', () => {
    expect(QUICK_SEARCH_DEBOUNCE_MS).toBe(250);
    expect(searchDelay('checkout')).toBe(250);
    expect(searchDelay('12')).toBe(250);
  });

  it('is nothing for an issue key, in any case, trimmed', () => {
    expect(searchDelay('WEB-12')).toBe(0);
    expect(searchDelay('web-12')).toBe(0);
    expect(searchDelay('  Web-12 ')).toBe(0);
  });

  it('is full for text that only looks like a key', () => {
    expect(searchDelay('WEB-')).toBe(250);
    expect(searchDelay('WEB-0')).toBe(250);
  });
});

describe('the projects query (GU-169)', () => {
  it('has the organization and the trimmed text in its key, under the projects key', () => {
    expect(projectSearchQueryOptions('org-1', ' web ').queryKey).toEqual(['projects', 'search', 'org-1', 'web']);
  });

  it('is another entry for another organization (Q9)', () => {
    expect(projectSearchQueryOptions('org-1', 'web').queryKey).not.toEqual(projectSearchQueryOptions('org-2', 'web').queryKey);
  });

  it('waits for a text', () => {
    expect(projectSearchQueryOptions('org-1', '   ').enabled).toBe(false);
    expect(projectSearchQueryOptions('org-1', 'web').enabled).toBe(true);
  });

  it('asks for one small page', () => {
    expect(SEARCH_LIMIT).toBe(5);
  });
});

describe('the issues query (GU-169)', () => {
  afterEach(() => vi.unstubAllGlobals());

  it('has the organization and the trimmed text in its key, under the issues key', () => {
    expect(issueSearchQueryOptions('org-1', ' web-12 ').queryKey).toEqual(['issues', 'search', 'org-1', 'web-12']);
  });

  it('is another entry for another organization (Q9)', () => {
    expect(issueSearchQueryOptions('org-1', 'web').queryKey).not.toEqual(issueSearchQueryOptions('org-2', 'web').queryKey);
  });

  it('waits for a text', () => {
    expect(issueSearchQueryOptions('org-1', '  ').enabled).toBe(false);
    expect(issueSearchQueryOptions('org-1', 'web').enabled).toBe(true);
  });

  it('asks for the issues of every project: one small page of the text, with no assignee', async () => {
    const page = { items: [], pageNumber: 1, pageSize: 5, totalRecords: 0, totalPages: 0 };
    const mock = mockFetch({
      '/api/issues?pageNumber=1&pageSize=5&searchTerm=web-12': [() => jsonResponse(200, { data: page, success: true, message: 'Success', statusCode: 200 })],
    });

    const result = await searchIssues({ page: 1, pageSize: SEARCH_LIMIT, q: 'web-12' });

    expect(mock).toHaveBeenCalledOnce();
    expect(String(mock.mock.calls[0]![0])).not.toContain('assigneeId');
    expect(result.items).toEqual([]);
  });

  it('sends the text as the list does: sorted and paged as the results page asks', async () => {
    const page = { items: [], pageNumber: 2, pageSize: 25, totalRecords: 30, totalPages: 2 };
    mockFetch({
      '/api/issues?pageNumber=2&pageSize=25&sortBy=key&searchTerm=a%26b+c': [() => jsonResponse(200, { data: page, success: true, message: 'Success', statusCode: 200 })],
    });

    const result = await searchIssues({ page: 2, sort: 'key', q: ' a&b c ' });

    expect(result.totalRecords).toBe(30);
  });
});