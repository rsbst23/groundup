import { describe, expect, it } from 'vitest';
import { Route as InvitationsRoute } from '../../routes/$org/admin.invitations';
import { Route as JoinLinksRoute } from '../../routes/$org/admin.join-links';
import { Route as MembersRoute } from '../../routes/$org/admin.members';
import { Route as PolicyRoute } from '../../routes/$org/admin.policies.$policyId';
import { Route as PoliciesRoute } from '../../routes/$org/admin.policies.index';
import { policyEditorSearchSchema } from '../policies/policySearch';
import { Route as RoleRoute } from '../../routes/$org/admin.roles.$roleId';
import { Route as RolesRoute } from '../../routes/$org/admin.roles.index';
import { roleDetailSearchSchema } from '../roles/roleSearch';
import { lastPageWithRows, listSearchSchema, nextSort, pageBackTarget, parseSort, toListSearch, toListState } from './listSearch';

describe('listSearchSchema', () => {
  it('keeps valid values', () => {
    expect(listSearchSchema.parse({ page: 3, sort: 'email desc', q: 'ali' })).toEqual({
      page: 3,
      sort: 'email desc',
      q: 'ali',
    });
  });

  it('accepts the string forms the URL can carry', () => {
    expect(listSearchSchema.parse({ page: '2', q: 123 })).toEqual({ page: 2, q: '123' });
  });

  it('drops invalid values instead of failing', () => {
    expect(
      listSearchSchema.parse({ page: 0, sort: 'email; drop', q: '   ' }),
    ).toEqual({ page: undefined, sort: undefined, q: undefined });
    expect(listSearchSchema.parse({ page: 'x', sort: 'email sideways' })).toEqual({
      page: undefined,
      sort: undefined,
      q: undefined,
    });
    expect(listSearchSchema.parse({ q: 'x'.repeat(201) }).q).toBeUndefined();
  });

  it('defaults to an empty view', () => {
    expect(toListState(listSearchSchema.parse({}))).toEqual({ page: 1, sort: undefined, q: undefined });
  });
});

describe('list routes', () => {
  it('validate their search params with the list schema', () => {
    for (const route of [RolesRoute, PoliciesRoute]) {
      expect(route.options.validateSearch).toBe(listSearchSchema);
    }
    // Lists with column filters (GU-92B) validate their filters' parameters too, and old ?status=1 links still filter
    for (const route of [MembersRoute, InvitationsRoute, JoinLinksRoute]) {
      const schema = route.options.validateSearch as { parse: (value: unknown) => Record<string, unknown> };
      expect(schema.parse({ page: 2, status: 2 })).toMatchObject({ page: 2, status: 2 });
    }
    expect(RoleRoute.options.validateSearch).toBe(roleDetailSearchSchema);
    expect(PolicyRoute.options.validateSearch).toBe(policyEditorSearchSchema);
  });
});

describe('toListSearch', () => {
  it('leaves the defaults out of the URL', () => {
    expect(toListSearch({ page: 1, sort: '', q: '  ' })).toEqual({ page: undefined, sort: undefined, q: undefined });
    expect(toListSearch({ page: 2, sort: 'email', q: ' ali ' })).toEqual({ page: 2, sort: 'email', q: 'ali' });
  });
});

describe('sorting', () => {
  it('parses the sort', () => {
    expect(parseSort(undefined)).toBeUndefined();
    expect(parseSort('email')).toEqual({ field: 'email', direction: 'asc' });
    expect(parseSort('email desc')).toEqual({ field: 'email', direction: 'desc' });
  });

  it('toggles a column, and starts another ascending', () => {
    expect(nextSort(undefined, 'email')).toBe('email');
    expect(nextSort('email', 'email')).toBe('email desc');
    expect(nextSort('email desc', 'email')).toBe('email');
    expect(nextSort('email desc', 'status')).toBe('status');
  });
});

describe('page back', () => {
  it('goes to the last page with rows when a later page came back empty', () => {
    expect(pageBackTarget({ items: [], pageNumber: 3, totalRecords: 30 }, 25)).toBe(2);
    expect(pageBackTarget({ items: [], pageNumber: 9, totalRecords: 5 }, 25)).toBe(1);
  });

  it('does nothing when the page has rows, is the first, or the list is empty', () => {
    expect(pageBackTarget({ items: [1], pageNumber: 3, totalRecords: 60 }, 25)).toBeUndefined();
    expect(pageBackTarget({ items: [], pageNumber: 1, totalRecords: 10 }, 25)).toBeUndefined();
    expect(pageBackTarget({ items: [], pageNumber: 2, totalRecords: 0 }, 25)).toBeUndefined();
  });

  it('counts pages', () => {
    expect(lastPageWithRows(0, 25)).toBe(1);
    expect(lastPageWithRows(25, 25)).toBe(1);
    expect(lastPageWithRows(26, 25)).toBe(2);
  });
});
