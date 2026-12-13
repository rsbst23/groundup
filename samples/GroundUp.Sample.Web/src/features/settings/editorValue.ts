import { SettingDataType, type SettingDefinitionDto } from '../../api/types';

/** What an editor holds: text for most types, a flag for Bool, a list for several options. */
export type EditorValue = string | boolean | string[];

function pad(n: number): string {
  return String(n).padStart(2, '0');
}

/** An ISO 8601 date-time as the `datetime-local` input wants it, in the browser's time zone. */
export function toLocalDateTime(iso: string): string {
  const date = new Date(iso);
  if (Number.isNaN(date.getTime())) {
    return '';
  }
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}T${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

/**
 * The editor's starting value for a stored value (GU-91 mockup 3). A secret starts empty: its value
 * is never sent to the browser.
 */
export function toEditorValue(definition: SettingDefinitionDto, stored: string | null): EditorValue {
  if (definition.allowMultiple) {
    try {
      const parsed: unknown = stored ? JSON.parse(stored) : [];
      return Array.isArray(parsed) ? parsed.filter((v): v is string => typeof v === 'string') : [];
    } catch {
      return [];
    }
  }
  if (definition.dataType === SettingDataType.Bool) {
    return stored?.toLowerCase() === 'true';
  }
  if (definition.isSecret || stored === null) {
    return '';
  }
  return definition.dataType === SettingDataType.DateTime ? toLocalDateTime(stored) : stored;
}

/** The value to send for what the editor holds: true/false, a JSON array, ISO 8601 UTC, or the text. */
export function fromEditorValue(definition: SettingDefinitionDto, value: EditorValue): string {
  if (Array.isArray(value)) {
    return JSON.stringify(value);
  }
  if (typeof value === 'boolean') {
    return value ? 'true' : 'false';
  }
  if (definition.dataType === SettingDataType.DateTime && value !== '') {
    const date = new Date(value);
    return Number.isNaN(date.getTime()) ? value : date.toISOString();
  }
  return value.trim();
}

/**
 * Why the editor's value cannot be saved yet, or null. Only what the browser can see at once (empty,
 * not JSON); the server checks the rest (type, range, options, pattern) and its message is shown.
 */
export function editorProblem(definition: SettingDefinitionDto, value: EditorValue): string | null {
  if (typeof value === 'string' && value.trim() === '') {
    return 'Enter a value, or clear it to inherit.';
  }
  if (Array.isArray(value) && value.length === 0) {
    return 'Pick at least one, or clear it to inherit.';
  }
  if (definition.dataType === SettingDataType.Json && typeof value === 'string') {
    try {
      JSON.parse(value);
    } catch {
      return 'Not valid JSON yet.';
    }
  }
  if (typeof value === 'string' && definition.maxLength !== null && value.length > definition.maxLength) {
    return `At most ${definition.maxLength} characters.`;
  }
  return null;
}
