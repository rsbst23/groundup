import Chip from '@mui/material/Chip';
import { scopeTagLabel } from './scopeTags';

/** A scope's labels as small chips (GU-69: Enterprise, Provisioning); nothing without labels. */
export function ScopeTagChips({ tags }: { tags?: string[] | null }) {
  if (!tags || tags.length === 0) {
    return null;
  }

  return (
    <>
      {tags.map((tag) => (
        <Chip key={tag} label={scopeTagLabel(tag)} size="small" variant="outlined" color={tag === 'provisioning' ? 'warning' : 'default'} />
      ))}
    </>
  );
}
