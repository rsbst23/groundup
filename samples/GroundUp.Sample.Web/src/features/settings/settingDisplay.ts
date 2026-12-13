import { SettingDataType, type ResolvedSettingDto, type SettingDefinitionDto } from '../../api/types';

/** The mask the API sends for a secret's value. */
export const SECRET_MASK = '***REDACTED***';

/** How a value reads in the pages (GU-91 mockup 3): a kind and its text. */
export type DisplayValue =
  | { kind: 'none' }
  | { kind: 'secret' }
  | { kind: 'text'; text: string }
  | { kind: 'chips'; labels: string[] };

function optionLabel(definition: SettingDefinitionDto, value: string): string {
  return definition.options.find((o) => o.value === value)?.label ?? value;
}

function parseList(value: string): string[] | null {
  try {
    const parsed: unknown = JSON.parse(value);
    return Array.isArray(parsed) && parsed.every((v) => typeof v === 'string') ? parsed : null;
  } catch {
    return null;
  }
}

/**
 * A stored value as the pages show it: Off/On, option labels, chips for several values, dates in the
 * browser's format, JSON on one line; a secret only says it is set.
 */
export function displayValue(definition: SettingDefinitionDto, value: string | null): DisplayValue {
  if (value === null || value === '') {
    return { kind: 'none' };
  }
  if (definition.isSecret || value === SECRET_MASK) {
    return { kind: 'secret' };
  }
  if (definition.allowMultiple) {
    const list = parseList(value);
    return list ? { kind: 'chips', labels: list.map((v) => optionLabel(definition, v)) } : { kind: 'text', text: value };
  }
  switch (definition.dataType) {
    case SettingDataType.Bool:
      return { kind: 'text', text: value.toLowerCase() === 'true' ? 'On' : 'Off' };
    case SettingDataType.DateTime: {
      const date = new Date(value);
      return { kind: 'text', text: Number.isNaN(date.getTime()) ? value : date.toLocaleString() };
    }
    case SettingDataType.Json:
      try {
        return { kind: 'text', text: JSON.stringify(JSON.parse(value)) };
      } catch {
        return { kind: 'text', text: value };
      }
    default:
      return { kind: 'text', text: definition.options.length > 0 ? optionLabel(definition, value) : value };
  }
}

/** Where a list row's value comes from: "here", the scope that sets it, or the default. */
export function sourceText(row: ResolvedSettingDto): { kind: 'here' | 'above' | 'default'; text: string } {
  if (row.sourceLevelKey === null) {
    return { kind: 'default', text: 'Default' };
  }
  return row.isInherited ? { kind: 'above', text: row.sourceName ?? row.sourceLevelKey } : { kind: 'here', text: 'here' };
}

/** "Whole number, 0 to 100", the type and its rules in words. */
export function typeText(definition: SettingDefinitionDto): string {
  const range =
    definition.minValue !== null && definition.maxValue !== null
      ? `, ${definition.minValue} to ${definition.maxValue}`
      : definition.minValue !== null
        ? `, at least ${definition.minValue}`
        : definition.maxValue !== null
          ? `, at most ${definition.maxValue}`
          : '';
  if (definition.allowMultiple) {
    return 'Several options';
  }
  if (definition.options.length > 0) {
    return 'One of the options';
  }
  switch (definition.dataType) {
    case SettingDataType.Int:
    case SettingDataType.Long:
      return `Whole number${range}`;
    case SettingDataType.Decimal:
      return `Number${range}`;
    case SettingDataType.Bool:
      return 'On or off';
    case SettingDataType.Date:
      return 'Date';
    case SettingDataType.DateTime:
      return 'Date and time';
    case SettingDataType.Json:
      return 'JSON';
    default:
      return definition.maxLength !== null ? `Text, at most ${definition.maxLength} characters` : 'Text';
  }
}