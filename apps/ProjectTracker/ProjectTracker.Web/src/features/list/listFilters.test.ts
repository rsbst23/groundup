import { afterAll, beforeAll, describe, expect, it } from 'vitest';
import { listPath } from '../../api/paging';
import { withQuery } from '../../api/query';
import {
  capMessage,
  chipText,
  filterQuery,
  formatFilter,
  parseFilter,
  type ListFilter,
} from './listFilters';
import { listSearchSchemaFor, toListSearch, toListState } from './listSearch';

const status: ListFilter = {
  kind: 'values',
  param: 'status',
  field: 'status',
  label: 'Status',
  options: [
    { value: '0', label: 'To Do' },
    { value: '1', label: 'In Progress' },
    { value: '2', label: 'Done' },
  ],
};
const title: ListFilter = { kind: 'contains', param: 'title', field: 'title', label: 'Title' };
const due: ListFilter = { kind: 'range', param: 'due', field: 'dueDate', label: 'Due', type: 'date' };
const updated: ListFilter = { kind: 'range', param: 'updated', field: 'updatedAt', label: 'Updated', type: 'timestamp' };
const flagged: ListFilter = { kind: 'flag', param: 'flagged', field: 'isFlagged', label: 'Flagged', yes: 'Flagged', no: 'Not flagged' };
const assignee: ListFilter = { kind: 'member', param: 'assignee', field: 'assigneeId', label: 'Assignee' };
const all = [status, title, due, updated, flagged, assignee];

const DANA = '11111111-2222-3333-4444-555555555555';

describe('parseFilter', () => {
  it('reads several values, from text or the number the router hands for one', () => {
    expect(parseFilter(status, '0,1')).toEqual(['0', '1']);
    expect(parseFilter(status, 1)).toEqual(['1']);
    expect(parseFilter(status, ' 2 , 2 ')).toEqual(['2']);
  });

  it('drops values that are not options, and the filter when none is left', () => {
    expect(parseFilter(status, '0,9')).toEqual(['0']);
    expect(parseFilter(status, '9')).toBeUndefined();
    expect(parseFilter(status, '')).toBeUndefined();
  });

  it('reads text, at most 200 characters', () => {
    expect(parseFilter(title, '  checkout ')).toBe('checkout');
    expect(parseFilter(title, 123)).toBe('123');
    expect(parseFilter(title, '   ')).toBeUndefined();
    expect(parseFilter(title, 'x'.repeat(201))).toBeUndefined();
  });

  it('reads a range with either end missing, and drops one that is not real days', () => {
    expect(parseFilter(due, '2027-01-01..2027-01-31')).toEqual({ from: '2027-01-01', to: '2027-01-31' });
    expect(parseFilter(due, '2027-01-01..')).toEqual({ from: '2027-01-01' });
    expect(parseFilter(due, '..2027-01-31')).toEqual({ to: '2027-01-31' });
    expect(parseFilter(due, '..')).toBeUndefined();
    expect(parseFilter(due, '2027-01-01')).toBeUndefined();
    expect(parseFilter(due, '2027-02-31..')).toBeUndefined();
    expect(parseFilter(due, '2027-1-1..')).toBeUndefined();
  });

  it('reads on/off from a boolean or its text', () => {
    expect(parseFilter(flagged, true)).toBe(true);
    expect(parseFilter(flagged, 'false')).toBe(false);
    expect(parseFilter(flagged, 'yes')).toBeUndefined();
  });

  it('reads people: none, me and ids, at most 20, any case', () => {
    expect(parseFilter(assignee, `none,ME,${DANA.toUpperCase()}`)).toEqual(['none', 'me', DANA]);
    expect(parseFilter(assignee, 'none,someone')).toBeUndefined();
    expect(parseFilter(assignee, Array.from({ length: 21 }, () => crypto.randomUUID()).join(','))).toBeUndefined();
  });
});

describe('formatFilter', () => {
  it('writes readable text, a number for one numeric value, a boolean for on/off', () => {
    expect(formatFilter(status, ['0', '1'])).toBe('0,1');
    expect(formatFilter(status, ['2'])).toBe(2);
    expect(formatFilter(assignee, ['none', DANA])).toBe(`none,${DANA}`);
    expect(formatFilter(due, { to: '2027-01-31' })).toBe('..2027-01-31');
    expect(formatFilter(flagged, false)).toBe(false);
    expect(formatFilter(title, ' checkout ')).toBe('checkout');
  });

  it('leaves an empty filter out', () => {
    expect(formatFilter(status, [])).toBeUndefined();
    expect(formatFilter(title, '  ')).toBeUndefined();
    expect(formatFilter(due, {})).toBeUndefined();
    expect(formatFilter(status, undefined)).toBeUndefined();
  });
});

describe('listSearchSchemaFor', () => {
  const schema = listSearchSchemaFor(all);

  it('keeps valid filters in their readable form and drops invalid ones', () => {
    expect(schema.parse({ status: '0,9', title: 'checkout', due: '2027-01-01..', flagged: 'true', assignee: 'none,bad', page: 2 })).toEqual({
      page: 2,
      status: 0,
      title: 'checkout',
      due: '2027-01-01..',
      flagged: true,
    });
  });

  it('opens an old ?status=1 link filtered on that status', () => {
    const search = schema.parse({ status: 1 });
    expect(search.status).toBe(1);
    expect(toListState(search, all).filters).toEqual({ status: ['1'] });
    expect(toListState(search, all).status).toBeUndefined();
  });

  it('reads the page size, dropping a number that is not a page size', () => {
    expect(schema.parse({ pageSize: '500' }).pageSize).toBe(500);
    expect(schema.parse({ pageSize: 0 }).pageSize).toBeUndefined();
    expect(schema.parse({ pageSize: 5000 }).pageSize).toBeUndefined();
  });
});

describe('toListState and toListSearch', () => {
  it('round-trip a view, leaving the defaults out', () => {
    const state = { page: 1, sort: 'key desc', pageSize: 25, filters: { status: ['0', '1'], assignee: ['me'], flagged: true } };
    const search = toListSearch(state, all);
    expect(search).toMatchObject({ status: '0,1', assignee: 'me', flagged: true, sort: 'key desc' });
    expect(search.page).toBeUndefined();
    expect(search.pageSize).toBeUndefined();
    expect(toListState(listSearchSchemaFor(all).parse(search), all)).toEqual({
      page: 1,
      sort: 'key desc',
      q: undefined,
      status: undefined,
      pageSize: undefined,
      filters: { status: ['0', '1'], assignee: ['me'], flagged: true },
    });
  });

  it('keep a page size other than the default', () => {
    expect(toListSearch({ page: 1, pageSize: 50 }).pageSize).toBe(50);
  });
});

describe('filterQuery', () => {
  let timeZone: string | undefined;
  beforeAll(() => {
    timeZone = process.env.TZ;
    process.env.TZ = 'America/New_York';
  });
  afterAll(() => {
    process.env.TZ = timeZone;
  });

  it('sends each kind as the API takes it', () => {
    expect(
      filterQuery(all, { status: ['0', '1'], title: 'checkout', due: { from: '2027-01-01', to: '2027-01-31' }, flagged: false }),
    ).toEqual([
      ['multiValueFilters[status]', '0'],
      ['multiValueFilters[status]', '1'],
      ['containsFilters[title]', 'checkout'],
      ['minFilters[dueDate]', '2027-01-01'],
      ['maxFilters[dueDate]', '2027-01-31'],
      ['filters[isFlagged]', 'false'],
    ]);
  });

  it('sends Unassigned as an empty value and Me as the viewer, or drops Me without one', () => {
    expect(filterQuery([assignee], { assignee: ['none', 'me', DANA] }, { userId: 'u-1' })).toEqual([
      ['multiValueFilters[assigneeId]', ''],
      ['multiValueFilters[assigneeId]', 'u-1'],
      ['multiValueFilters[assigneeId]', DANA],
    ]);
    expect(filterQuery([assignee], { assignee: ['me'] })).toEqual([]);
  });

  it('sends a timestamp range as the person\'s own days, in UTC', () => {
    expect(filterQuery([updated], { updated: { from: '2027-01-01', to: '2027-01-31' } })).toEqual([
      ['minFilters[updatedAt]', '2027-01-01T05:00:00.000Z'],
      ['maxFilters[updatedAt]', '2027-02-01T04:59:59.999Z'],
    ]);
  });

  it('sends nothing for empty filters', () => {
    expect(filterQuery(all, { status: [], title: ' ', due: {} })).toEqual([]);
    expect(filterQuery(all, undefined)).toEqual([]);
  });
});

describe('listPath with column filters', () => {
  it('adds the filters, repeating keys, and the address\'s page size', () => {
    const path = listPath('/api/x', { page: 2, pageSize: 50, filters: { status: ['0', '1'], assignee: ['none'] } }, 25, { filters: all });
    const params = new URL(path, 'http://test').searchParams;
    expect(params.get('pageNumber')).toBe('2');
    expect(params.get('pageSize')).toBe('50');
    expect(params.getAll('multiValueFilters[status]')).toEqual(['0', '1']);
    expect(params.getAll('multiValueFilters[assigneeId]')).toEqual(['']);
  });

  it('is unchanged for a list without column filters', () => {
    expect(listPath('/api/x', { page: 1, status: 2 })).toBe('/api/x?pageNumber=1&pageSize=25&filters%5Bstatus%5D=2');
  });

  it('withQuery repeats an array', () => {
    expect(withQuery('/p', { a: ['1', '2'], b: undefined })).toBe('/p?a=1&a=2');
  });
});

describe('chipText', () => {
  it('says each kind in words', () => {
    expect(chipText(status, ['0', '1'])).toBe('Status: To Do, In Progress');
    expect(chipText(title, 'checkout')).toBe('Title: "checkout"');
    expect(chipText(flagged, true)).toBe('Flagged: Flagged');
    expect(chipText(flagged, false)).toBe('Flagged: Not flagged');
  });

  it('names people, and someone no longer found', () => {
    expect(chipText(assignee, ['none', 'me', DANA], new Map([[DANA, 'Dana']]))).toBe('Assignee: Unassigned, Me, Dana');
    expect(chipText(assignee, [DANA])).toBe('Assignee: Someone removed');
  });

  it('says a range in the person\'s locale', () => {
    // Intl puts thin spaces around the dash; compare the words
    expect(chipText(due, { from: '2027-01-01', to: '2027-01-31' }, undefined, 'en-US').replace(/\s+/g, ' ')).toBe('Due: Jan 1 – 31, 2027');
    expect(chipText(due, { from: '2027-01-01' }, undefined, 'en-US')).toBe('Due: from Jan 1, 2027');
    expect(chipText(due, { to: '2027-01-31' }, undefined, 'en-US')).toBe('Due: until Jan 31, 2027');
  });
});

describe('capMessage', () => {
  it('speaks only when the API returned fewer per page than asked', () => {
    expect(capMessage(500, 100)).toBe('At most 100 per page.');
    expect(capMessage(50, 50)).toBeUndefined();
    expect(capMessage(undefined, 25)).toBeUndefined();
  });
});
