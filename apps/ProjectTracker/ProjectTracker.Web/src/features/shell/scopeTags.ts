/** The scope labels the API sends (GU-69, TenantTags). */
export const SCOPE_TAG = { enterprise: 'enterprise', provisioning: 'provisioning' } as const;

/** A label's text; an unknown one shows as sent. */
export function scopeTagLabel(tag: string): string {
  switch (tag) {
    case SCOPE_TAG.enterprise:
      return 'Enterprise';
    case SCOPE_TAG.provisioning:
      return 'Provisioning';
    default:
      return tag;
  }
}

/** Whether a scope carries a label. */
export function hasTag(tags: string[] | null | undefined, tag: string): boolean {
  return tags?.includes(tag) ?? false;
}
