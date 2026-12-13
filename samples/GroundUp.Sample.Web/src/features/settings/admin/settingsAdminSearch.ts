import { z } from 'zod';
import type { DefinitionsListView } from '../../../api/settingsAdmin';
import { listSearchSchema, toListSearch, toListState } from '../../list/listSearch';
import { settingsSearchSchema } from '../settingsSearch';

/** The admin page's tabs (GU-91, requirement 6.1). */
export const ADMIN_TABS = ['definitions', 'groups', 'levels'] as const;
export type AdminTab = (typeof ADMIN_TABS)[number];

/**
 * The admin page's search params: the tab, and the shown tab's list view (a tab change starts it
 * afresh). The group and data type filter the definitions.
 */
export const settingsAdminSearchSchema = listSearchSchema.extend({
  tab: z.enum(ADMIN_TABS).optional().catch(undefined),
  group: settingsSearchSchema.shape.group,
  dataType: z.coerce.number().int().min(0).max(7).optional().catch(undefined),
});

export type SettingsAdminSearch = z.infer<typeof settingsAdminSearchSchema>;

export function toAdminTab(search: SettingsAdminSearch): AdminTab {
  return search.tab ?? 'definitions';
}

export function toDefinitionsView(search: SettingsAdminSearch): DefinitionsListView {
  return { ...toListState(search), group: search.group, dataType: search.dataType };
}

/** The search params for a tab and its view; the definitions tab is the default and not written. */
export function toSettingsAdminSearch(tab: AdminTab, view: DefinitionsListView): SettingsAdminSearch {
  return {
    ...toListSearch(view),
    tab: tab === 'definitions' ? undefined : tab,
    group: tab === 'definitions' ? view.group || undefined : undefined,
    dataType: tab === 'definitions' ? view.dataType : undefined,
  };
}
