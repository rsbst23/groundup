import { describe, expect, it } from 'vitest';
import { SettingDataType } from '../../api/types';
import { editorProblem, fromEditorValue, toEditorValue, toLocalDateTime } from './editorValue';
import { definition } from './settingDisplay.test';

describe('toEditorValue', () => {
  it('starts text empty when nothing is stored, and as the stored text otherwise', () => {
    expect(toEditorValue(definition(), null)).toBe('');
    expect(toEditorValue(definition({ dataType: SettingDataType.Int }), '42')).toBe('42');
  });

  it('reads a flag in any case', () => {
    const bool = definition({ dataType: SettingDataType.Bool });
    expect(toEditorValue(bool, 'True')).toBe(true);
    expect(toEditorValue(bool, 'false')).toBe(false);
    expect(toEditorValue(bool, null)).toBe(false);
  });

  it('never starts a secret with its value', () => {
    expect(toEditorValue(definition({ isSecret: true }), '***REDACTED***')).toBe('');
  });

  it('reads several values from a JSON array and ignores anything else', () => {
    const many = definition({ allowMultiple: true });
    expect(toEditorValue(many, '["a","b"]')).toEqual(['a', 'b']);
    expect(toEditorValue(many, '["a",1]')).toEqual(['a']);
    expect(toEditorValue(many, '{"a":1}')).toEqual([]);
    expect(toEditorValue(many, 'not json')).toEqual([]);
    expect(toEditorValue(many, null)).toEqual([]);
  });

  it('shows a stored UTC date-time in local time', () => {
    const date = new Date(2026, 2, 5, 9, 7);
    expect(toEditorValue(definition({ dataType: SettingDataType.DateTime }), date.toISOString())).toBe('2026-03-05T09:07');
    expect(toLocalDateTime('nonsense')).toBe('');
  });
});

describe('fromEditorValue', () => {
  it('sends flags, lists and trimmed text', () => {
    expect(fromEditorValue(definition(), true)).toBe('true');
    expect(fromEditorValue(definition(), false)).toBe('false');
    expect(fromEditorValue(definition({ allowMultiple: true }), ['a', 'b'])).toBe('["a","b"]');
    expect(fromEditorValue(definition(), '  hi  ')).toBe('hi');
  });

  it('sends a local date-time as UTC, and round-trips with toEditorValue', () => {
    const dateTime = definition({ dataType: SettingDataType.DateTime });
    const sent = fromEditorValue(dateTime, '2026-03-05T09:07');
    expect(sent).toBe(new Date(2026, 2, 5, 9, 7).toISOString());
    expect(toEditorValue(dateTime, sent)).toBe('2026-03-05T09:07');
    expect(fromEditorValue(dateTime, '')).toBe('');
  });
});

describe('editorProblem', () => {
  it('asks for a value when the text or the list is empty', () => {
    expect(editorProblem(definition(), '   ')).toBe('Enter a value, or clear it to inherit.');
    expect(editorProblem(definition(), 'x')).toBeNull();
    expect(editorProblem(definition(), false)).toBeNull();
    expect(editorProblem(definition({ allowMultiple: true }), [])).toBe('Pick at least one, or clear it to inherit.');
    expect(editorProblem(definition({ allowMultiple: true }), ['a'])).toBeNull();
  });

  it('checks JSON and the length limit', () => {
    const json = definition({ dataType: SettingDataType.Json });
    expect(editorProblem(json, '{"a":')).toBe('Not valid JSON yet.');
    expect(editorProblem(json, '{"a":1}')).toBeNull();
    expect(editorProblem(definition({ maxLength: 3 }), 'abcd')).toBe('At most 3 characters.');
    expect(editorProblem(definition({ maxLength: 3 }), 'abc')).toBeNull();
  });
});
