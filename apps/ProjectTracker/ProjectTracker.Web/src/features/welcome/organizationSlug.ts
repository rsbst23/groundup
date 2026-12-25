/**
 * The address word the API gives a new organization (GroundUp's SlugGenerator.FromOrganizationName), for the preview
 * on /welcome (GU-167, design 7): lower case, every run of other characters one hyphen, no hyphen at either end, and
 * `org` when nothing is left. The API adds `-2`, `-3`… when the word is taken, so the preview is what it asks for.
 */
export function organizationSlug(name: string): string {
  const slug = name
    .toLowerCase()
    .replace(/[^a-z0-9-]+/g, '-')
    .replace(/-{2,}/g, '-')
    .replace(/^-+|-+$/g, '');
  return slug || 'org';
}
