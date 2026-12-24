import { describe, expect, it } from 'vitest';
import { QUICK_SEARCH_DEBOUNCE_MS, SEARCH_LIMIT } from './searchConstants';
import { projectSearchQueryOptions, searchDelay } from './searchQueries';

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
