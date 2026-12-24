import { Inbox, FolderKanban, type LucideIcon } from 'lucide-react';
import type { SettingsArea } from '../shell/settingsAreas';
import { SEARCH_LIMIT } from './searchConstants';

/** A page quick search can open (GU-169): its label, the area it is in, and its address. */
export interface SearchPage {
  /** The address, which is also what identifies the page. */
  href: string;
  label: string;
  /** The area's title (Organization settings, Your work, ...), shown beside the label and searched with it. */
  area: string;
  icon: LucideIcon;
}

/** The title of the pages that are work, not settings (For you, Projects). */
export const YOUR_WORK = 'Your work';

/**
 * What the pages are built from. The settings areas arrive already filtered by what the person may open (the same
 * `SettingsArea` the settings menus show), so search never decides a permission itself. An area is null when it does
 * not apply here (no project open, not a System Admin, ...).
 */
export interface SearchAreas {
  forYouHref: string | null;
  projectsHref: string | null;
  /** The open project's settings. */
  project: SettingsArea | null;
  organization: SettingsArea | null;
  personal: SettingsArea | null;
  system: SettingsArea | null;
}

/** Every page the person may open here, in the order the areas are shown: work, project, organization, personal, system. */
export function searchPages(areas: SearchAreas): SearchPage[] {
  const pages: SearchPage[] = [];
  if (areas.forYouHref) {
    pages.push({ href: areas.forYouHref, label: 'For you', area: YOUR_WORK, icon: Inbox });
  }
  if (areas.projectsHref) {
    pages.push({ href: areas.projectsHref, label: 'Projects', area: YOUR_WORK, icon: FolderKanban });
  }
  for (const area of [areas.project, areas.organization, areas.personal, areas.system]) {
    for (const group of area?.groups ?? []) {
      for (const entry of group.entries) {
        pages.push({ href: entry.href, label: entry.label, area: area!.title, icon: entry.icon });
      }
    }
  }
  return pages;
}

/** Splits a text into lower-case words. */
function words(text: string): string[] {
  return text.toLowerCase().split(/\s+/).filter((word) => word !== '');
}

/**
 * The pages the text finds, in their order, at most `limit`: every word of the text is part of the page's label or its
 * area's title (`org mem` finds Organization settings, Members; `audit` finds each Audit log). No text: none.
 */
export function filterPages(pages: readonly SearchPage[], text: string, limit: number = SEARCH_LIMIT): SearchPage[] {
  const wanted = words(text);
  if (wanted.length === 0) {
    return [];
  }
  return pages
    .filter((page) => {
      const haystack = `${page.label} ${page.area}`.toLowerCase();
      return wanted.every((word) => haystack.includes(word));
    })
    .slice(0, limit);
}

/** The pages shown before typing (Q5): For you and Projects. */
export function commonPages(pages: readonly SearchPage[]): SearchPage[] {
  return pages.filter((page) => page.area === YOUR_WORK);
}
