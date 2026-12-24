import { FolderKanban, Users } from 'lucide-react';
import { describe, expect, it } from 'vitest';
import type { SettingsArea } from '../shell/settingsAreas';
import { commonPages, filterPages, searchPages, YOUR_WORK, type SearchAreas } from './searchPages';

const area = (title: string, groups: Record<string, string[]>): SettingsArea => ({
  title,
  subtitle: null,
  groups: Object.entries(groups).map(([name, labels]) => ({
    title: name,
    entries: labels.map((label) => ({ label, href: `/${title.toLowerCase().replace(/\W+/g, '-')}/${label.toLowerCase().replace(/\W+/g, '-')}`, icon: Users })),
  })),
});

const organization = area('Organization settings', { Organization: ['Projects'], People: ['Members', 'Invitations'], Activity: ['Audit log', 'Events'] });
const project = area('Project settings', { Settings: ['Details', 'Members', 'Roles'] });
const personal = area('Personal settings', { Account: ['Profile'] });
const system = area('System administration', { Activity: ['Audit log', 'Events'] });

const base: SearchAreas = { forYouHref: '/acme/for-you', projectsHref: '/acme/projects', project: null, organization: null, personal: null, system: null };
const labels = (areas: SearchAreas) => searchPages(areas).map((p) => `${p.area}: ${p.label}`);

describe('the pages quick search can open (GU-169)', () => {
  it('has For you and Projects for anyone in an organization', () => {
    expect(labels(base)).toEqual(['Your work: For you', 'Your work: Projects']);
  });

  it('adds the areas the person may open, in the order work, project, organization, personal, system', () => {
    expect(labels({ ...base, organization, project, personal, system })).toEqual([
      'Your work: For you',
      'Your work: Projects',
      'Project settings: Details',
      'Project settings: Members',
      'Project settings: Roles',
      'Organization settings: Projects',
      'Organization settings: Members',
      'Organization settings: Invitations',
      'Organization settings: Audit log',
      'Organization settings: Events',
      'Personal settings: Profile',
      'System administration: Audit log',
      'System administration: Events',
    ]);
  });

  it('has no page of an area that does not apply (no project open, not a System Admin)', () => {
    const pages = labels({ ...base, organization, personal });
    expect(pages.some((p) => p.startsWith('Project settings'))).toBe(false);
    expect(pages.some((p) => p.startsWith('System administration'))).toBe(false);
  });

  it('shows only the pages the area holds: a member with a few pages sees only those', () => {
    const few = area('Organization settings', { Organization: ['Projects'] });
    expect(labels({ ...base, organization: few })).toEqual(['Your work: For you', 'Your work: Projects', 'Organization settings: Projects']);
  });

  it('leaves out For you and Projects when they have no address', () => {
    expect(labels({ ...base, forYouHref: null, projectsHref: null, personal })).toEqual(['Personal settings: Profile']);
  });

  it("uses the entry's address and icon", () => {
    const page = searchPages({ ...base, organization }).find((p) => p.label === 'Members')!;
    expect(page.href).toBe('/organization-settings/members');
    expect(page.icon).toBe(Users);
    expect(searchPages(base)[1]!.icon).toBe(FolderKanban);
  });
});

describe('finding pages by text', () => {
  const pages = searchPages({ ...base, organization, project, personal, system });

  it('finds by label, ignoring case', () => {
    expect(filterPages(pages, 'INVIT').map((p) => p.label)).toEqual(['Invitations']);
  });

  it("finds by the area's title: every page of Personal settings", () => {
    expect(filterPages(pages, 'personal').map((p) => p.label)).toEqual(['Profile']);
  });

  it('finds by words of the label and the area together', () => {
    expect(filterPages(pages, 'org mem').map((p) => `${p.area}: ${p.label}`)).toEqual(['Organization settings: Members']);
    expect(filterPages(pages, 'members organization').map((p) => p.area)).toEqual(['Organization settings']);
  });

  it('finds each area with the same page name, in the areas order', () => {
    expect(filterPages(pages, 'audit').map((p) => p.area)).toEqual(['Organization settings', 'System administration']);
  });

  it('finds nothing for an empty text or no match', () => {
    expect(filterPages(pages, '')).toEqual([]);
    expect(filterPages(pages, '   ')).toEqual([]);
    expect(filterPages(pages, 'zzz')).toEqual([]);
  });

  it('holds at most 5 by default, or the limit given', () => {
    expect(filterPages(pages, 'e')).toHaveLength(5);
    expect(filterPages(pages, 'e', 2)).toHaveLength(2);
  });

  it('does not find a page the person may not open (it is not in the list)', () => {
    expect(filterPages(searchPages({ ...base, organization: area('Organization settings', { Organization: ['Projects'] }) }), 'audit')).toEqual([]);
  });
});

describe('the pages before typing (Q5)', () => {
  it('are For you and Projects', () => {
    const pages = searchPages({ ...base, organization, personal });
    expect(commonPages(pages).map((p) => p.label)).toEqual(['For you', 'Projects']);
    expect(commonPages(pages).every((p) => p.area === YOUR_WORK)).toBe(true);
  });
});
