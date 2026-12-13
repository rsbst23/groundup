import { describe, expect, it } from 'vitest';
import { settingSearchSchema } from './settingsSearch';

describe('settingSearchSchema', () => {
  it('reads Only show overrides from the URL', () => {
    expect(settingSearchSchema.parse({ overrides: true })).toEqual({ overrides: true });
    expect(settingSearchSchema.parse({ overrides: 'true' })).toEqual({ overrides: true });
  });

  it('treats anything else as off, and no value as no value', () => {
    expect(settingSearchSchema.parse({ overrides: 'yes' })).toEqual({ overrides: false });
    expect(settingSearchSchema.parse({ overrides: false })).toEqual({ overrides: false });
    expect(settingSearchSchema.parse({})).toEqual({});
  });
});
