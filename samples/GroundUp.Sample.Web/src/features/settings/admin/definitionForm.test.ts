import { describe, expect, it } from 'vitest';
import { SettingDataType } from '../../../api/types';
import { definition } from '../settingDisplay.test';
import { definitionProblems, toDefinitionForm, toDefinitionRequest, type DefinitionForm } from './definitionForm';

function form(overrides: Partial<DefinitionForm> = {}): DefinitionForm {
  return { ...toDefinitionForm(undefined, ['l1']), key: 'demo.new', displayName: 'New', ...overrides };
}

describe('toDefinitionForm', () => {
  it('starts a new definition as a visible text setting at the given levels', () => {
    const empty = toDefinitionForm(undefined, ['l1', 'l2']);
    expect(empty).toMatchObject({ key: '', dataType: SettingDataType.String, isVisible: true, displayOrder: '0', allowedLevelIds: ['l1', 'l2'] });
  });

  it('reads an existing definition, numbers as text and options in order', () => {
    const existing = definition({
      key: 'demo.count',
      maxLength: 10,
      minLength: null,
      groupId: 'g1',
      allowedLevelIds: ['l3'],
      options: [
        { id: 'o2', value: 'b', label: 'B', displayOrder: 2, isDefault: false, parentOptionValue: null },
        { id: 'o1', value: 'a', label: 'A', displayOrder: 1, isDefault: false, parentOptionValue: null },
      ],
    });
    expect(toDefinitionForm(existing, ['ignored'])).toMatchObject({
      key: 'demo.count',
      maxLength: '10',
      minLength: '',
      groupId: 'g1',
      allowedLevelIds: ['l3'],
      options: [
        { value: 'a', label: 'A', displayOrder: '1' },
        { value: 'b', label: 'B', displayOrder: '2' },
      ],
    });
  });
});

describe('toDefinitionRequest', () => {
  it('trims, sends empty text as null and numbers as numbers', () => {
    const request = toDefinitionRequest(form({ key: ' demo.new ', description: '  ', maxLength: ' 20 ', displayOrder: '', groupId: '' }));
    expect(request).toMatchObject({ key: 'demo.new', description: null, maxLength: 20, minLength: null, displayOrder: 0, groupId: null });
  });

  it('drops empty option rows and labels an option by its value when it has no label', () => {
    const request = toDefinitionRequest(
      form({
        options: [
          { value: 'red', label: '', displayOrder: '' },
          { value: ' ', label: 'Nothing', displayOrder: '5' },
          { value: 'blue', label: 'Blue', displayOrder: '7' },
        ],
      }),
    );
    expect(request.options).toEqual([
      { value: 'red', label: 'red', displayOrder: 0, isDefault: false, parentOptionValue: null },
      { value: 'blue', label: 'Blue', displayOrder: 7, isDefault: false, parentOptionValue: null },
    ]);
  });

  it('sends the dependency only with a key', () => {
    expect(toDefinitionRequest(form({ dependsOnOperator: 'Equals', dependsOnValue: 'x' }))).toMatchObject({
      dependsOnKey: null,
      dependsOnOperator: null,
      dependsOnValue: null,
    });
    expect(toDefinitionRequest(form({ dependsOnKey: 'demo.enabled', dependsOnOperator: 'Equals', dependsOnValue: 'true' }))).toMatchObject({
      dependsOnKey: 'demo.enabled',
      dependsOnOperator: 'Equals',
      dependsOnValue: 'true',
    });
  });

  it('round-trips an existing definition', () => {
    const existing = definition({ key: 'demo.x', maxValue: '100', regexPattern: '^a$', allowedLevelIds: ['l1'] });
    const expected: Record<string, unknown> = { ...existing, options: [] };
    delete expected.id;
    expect(toDefinitionRequest(toDefinitionForm(existing))).toEqual(expected);
  });
});

describe('definitionProblems', () => {
  it('accepts a minimal form', () => {
    expect(definitionProblems(form())).toEqual({});
  });

  it('needs a key in the allowed characters and a name', () => {
    expect(definitionProblems(form({ key: '' })).key).toBeDefined();
    expect(definitionProblems(form({ key: '.starts-with-dot' })).key).toBeDefined();
    expect(definitionProblems(form({ key: 'has space' })).key).toBeDefined();
    expect(definitionProblems(form({ displayName: ' ' })).displayName).toBe('A name is needed.');
  });

  it('checks the numbers, the lengths and the pattern', () => {
    expect(definitionProblems(form({ displayOrder: '1.5' })).displayOrder).toBe('A whole number.');
    expect(definitionProblems(form({ minLength: '-1' })).minLength).toBe('A whole number, 0 or more.');
    expect(definitionProblems(form({ minLength: '5', maxLength: '3' })).maxLength).toBe('At least the minimum length.');
    expect(definitionProblems(form({ regexPattern: '(' })).regexPattern).toBe('Not a valid pattern.');
  });

  it('checks the options and the dependency', () => {
    const twice = [
      { value: 'a', label: 'A', displayOrder: '1' },
      { value: 'a', label: 'Again', displayOrder: '2' },
    ];
    expect(definitionProblems(form({ options: twice })).options).toBe('Each option needs its own value.');
    expect(definitionProblems(form({ options: [{ value: 'a', label: '', displayOrder: 'x' }] })).options).toBe('An option order is a whole number.');
    expect(definitionProblems(form({ allowMultiple: true })).options).toBe('Several values at once needs options to pick from.');
    expect(definitionProblems(form({ dependsOnKey: 'demo.enabled' })).dependsOnOperator).toBeDefined();
  });
});
