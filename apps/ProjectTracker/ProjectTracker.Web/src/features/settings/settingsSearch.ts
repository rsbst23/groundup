import { z } from 'zod';
import { listSearchSchema, toListSearch, toListState } from '../list/listSearch';
import type { SettingsListView } from '../../api/settings';

/** The settings list's search params: the list view and the group filter (GU-91). */
export const settingsSearchSchema = listSearchSchema.extend({
  group: z.preprocess((v) => (typeof v === 'number' ? String(v) : v), z.string().regex(/^[A-Za-z0-9._-]{1,100}$/).optional()).catch(undefined),
});

export type SettingsSearch = z.infer<typeof settingsSearchSchema>;

export function toSettingsView(search: SettingsSearch): SettingsListView {
  return { ...toListState(search), group: search.group };
}

export function toSettingsSearch(view: SettingsListView): SettingsSearch {
  return { ...toListSearch(view), group: view.group || undefined };
}

/** A setting's page: "Only show overrides" is in the URL, so a refresh or a copied link keeps it (GU-91). */
export type SettingSearch = z.infer<typeof settingSearchSchema>;

export const settingSearchSchema = z.object({
  overrides: z.preprocess((v) => v === true || v === 'true', z.boolean()).optional().catch(undefined),
});
