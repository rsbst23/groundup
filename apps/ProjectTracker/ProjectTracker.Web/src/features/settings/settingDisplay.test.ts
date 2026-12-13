import { describe, expect, it } from 'vitest';
import { SettingDataType, type ResolvedSettingDto, type SettingDefinitionDto } from '../../api/types';
import { displayValue, sourceText, typeText } from './settingDisplay';

export function definition(overrides: Partial<SettingDefinitionDto> = {}): SettingDefinitionDto {
  return {
    id: 'd1', key: 'demo.x', dataType: SettingDataType.String, defaultValue: null, groupId: null, displayName: 'X',
    description: null, placeholder: null, category: null, displayOrder: 0, isVisible: true, isReadOnly: false,
    allowMultiple: false, isEncrypted: false, isSecret: false, isRequired: false, minValue: null, maxValue: null,
    minLength: null, maxLength: null, regexPattern: null, validationMessage: null, dependsOnKey: null, dependsOnOperator: null,
    dependsOnValue: null, allowedLevelIds: [], options: [],
    ...overrides,
  };
}

const colors = [
  { id: 'o1', value: 'red', label: 'Red', displayOrder: 0, isDefault: false, parentOptionValue: null },
  { id: 'o2', value: 'green', label: 'Green', displayOrder: 1, isDefault: false, parentOptionValue: null },
];

describe('displayValue', () => {
  it('shows nothing, a secret, on and off', () => {
    expect(displayValue(definition(), null)).toEqual({ kind: 'none' });
    expect(displayValue(definition({ isSecret: true }), '***REDACTED***')).toEqual({ kind: 'secret' });
    expect(displayValue(definition({ dataType: SettingDataType.Bool }), 'true')).toEqual({ kind: 'text', text: 'On' });
    expect(displayValue(definition({ dataType: SettingDataType.Bool }), 'False')).toEqual({ kind: 'text', text: 'Off' });
  });

  it('shows option labels, and chips for several values', () => {
    expect(displayValue(definition({ options: colors }), 'green')).toEqual({ kind: 'text', text: 'Green' });
    expect(displayValue(definition({ options: colors, allowMultiple: true }), '["red","green"]')).toEqual({ kind: 'chips', labels: ['Red', 'Green'] });
  });

  it('shows JSON on one line, and leaves a value it cannot parse as it is', () => {
    expect(displayValue(definition({ dataType: SettingDataType.Json }), '{ "a": [1, 2] }')).toEqual({ kind: 'text', text: '{"a":[1,2]}' });
    expect(displayValue(definition({ dataType: SettingDataType.Json }), '{')).toEqual({ kind: 'text', text: '{' });
  });
});

describe('sourceText', () => {
  const row = (overrides: Partial<ResolvedSettingDto>): ResolvedSettingDto => ({
    definition: definition(), effectiveValue: '1', sourceLevelId: 'l', sourceScopeId: 's', isInherited: false,
    sourceLevelKey: 'tenant', sourceName: 'Acme', ...overrides,
  });

  it('says here, the scope above, or default', () => {
    expect(sourceText(row({}))).toEqual({ kind: 'here', text: 'here' });
    expect(sourceText(row({ isInherited: true, sourceLevelKey: 'system', sourceName: 'System' }))).toEqual({ kind: 'above', text: 'System' });
    expect(sourceText(row({ isInherited: true, sourceLevelKey: null, sourceName: null }))).toEqual({ kind: 'default', text: 'Default' });
  });
});

describe('typeText', () => {
  it('names the type and its range', () => {
    expect(typeText(definition({ dataType: SettingDataType.Int, minValue: '0', maxValue: '100' }))).toBe('Whole number, 0 to 100');
    expect(typeText(definition({ options: colors }))).toBe('One of the options');
    expect(typeText(definition({ options: colors, allowMultiple: true }))).toBe('Several options');
    expect(typeText(definition({ maxLength: 50 }))).toBe('Text, at most 50 characters');
  });
});