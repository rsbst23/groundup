import { describe, expect, it } from 'vitest';
import { settingsAdminSearchSchema, toAdminTab, toDefinitionsView, toSettingsAdminSearch } from './settingsAdminSearch';

describe('settingsAdminSearchSchema', () => {
  it('reads the tab, the list view and the filters', () => {
    const search = settingsAdminSearchSchema.parse({ tab: 'groups', page: '2', sort: 'key desc', q: 'demo', group: 'demo', dataType: '4' });
    expect(search).toEqual({ tab: 'groups', page: 2, sort: 'key desc', q: 'demo', group: 'demo', dataType: 4 });
  });

  it('drops what does not match', () => {
    expect(settingsAdminSearchSchema.parse({ tab: 'nope', dataType: '9', group: '<b>' })).toEqual({});
  });

  it('starts on the definitions', () => {
    expect(toAdminTab(settingsAdminSearchSchema.parse({}))).toBe('definitions');
    expect(toDefinitionsView(settingsAdminSearchSchema.parse({ dataType: '0' }))).toMatchObject({ page: 1, dataType: 0 });
  });
});

describe('toSettingsAdminSearch', () => {
  it('writes the definitions view without the tab', () => {
    expect(toSettingsAdminSearch('definitions', { page: 1, q: 'x', group: 'demo', dataType: 0 })).toEqual({
      q: 'x',
      group: 'demo',
      dataType: 0,
    });
  });

  it('keeps the definitions filters off the other tabs', () => {
    expect(toSettingsAdminSearch('groups', { page: 3, group: 'demo', dataType: 1 })).toEqual({ tab: 'groups', page: 3 });
  });
});
