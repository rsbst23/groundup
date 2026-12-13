import { SettingDataType, type SettingDefinitionDto, type SettingDefinitionRequest } from '../../../api/types';

/** An option row in the form: text fields as typed. */
export interface OptionRow {
  value: string;
  label: string;
  displayOrder: string;
}

/**
 * The definition form (GU-91, requirement 6.2): every field as the inputs hold it (numbers as text,
 * empty for none), so a half-typed value is not lost.
 */
export interface DefinitionForm {
  key: string;
  displayName: string;
  description: string;
  groupId: string;
  category: string;
  displayOrder: string;
  dataType: SettingDataType;
  defaultValue: string;
  placeholder: string;
  isRequired: boolean;
  minValue: string;
  maxValue: string;
  minLength: string;
  maxLength: string;
  regexPattern: string;
  validationMessage: string;
  allowMultiple: boolean;
  options: OptionRow[];
  allowedLevelIds: string[];
  isVisible: boolean;
  isReadOnly: boolean;
  isSecret: boolean;
  isEncrypted: boolean;
  dependsOnKey: string;
  dependsOnOperator: string;
  dependsOnValue: string;
}

/** The dependency operators (SettingDependencyOperator in GroundUp.Core); In takes comma-separated values. */
export const DEPENDENCY_OPERATORS = ['Equals', 'NotEquals', 'Contains', 'In'] as const;

/** The data types in the order the form offers them, with their names. */
export const DATA_TYPES: { value: SettingDataType; label: string }[] = [
  { value: SettingDataType.String, label: 'Text' },
  { value: SettingDataType.Int, label: 'Whole number' },
  { value: SettingDataType.Long, label: 'Large whole number' },
  { value: SettingDataType.Decimal, label: 'Decimal' },
  { value: SettingDataType.Bool, label: 'On/off' },
  { value: SettingDataType.Date, label: 'Date' },
  { value: SettingDataType.DateTime, label: 'Date and time' },
  { value: SettingDataType.Json, label: 'JSON' },
];

const text = (v: string | null | undefined) => v ?? '';
const numberText = (v: number | null | undefined) => (v === null || v === undefined ? '' : String(v));

/** The form for an existing definition, or a new one (a visible text setting allowed at `defaultLevelIds`). */
export function toDefinitionForm(definition?: SettingDefinitionDto, defaultLevelIds: string[] = []): DefinitionForm {
  return {
    key: text(definition?.key),
    displayName: text(definition?.displayName),
    description: text(definition?.description),
    groupId: text(definition?.groupId),
    category: text(definition?.category),
    displayOrder: numberText(definition?.displayOrder ?? 0),
    dataType: definition?.dataType ?? SettingDataType.String,
    defaultValue: text(definition?.defaultValue),
    placeholder: text(definition?.placeholder),
    isRequired: definition?.isRequired ?? false,
    minValue: text(definition?.minValue),
    maxValue: text(definition?.maxValue),
    minLength: numberText(definition?.minLength),
    maxLength: numberText(definition?.maxLength),
    regexPattern: text(definition?.regexPattern),
    validationMessage: text(definition?.validationMessage),
    allowMultiple: definition?.allowMultiple ?? false,
    options: [...(definition?.options ?? [])]
      .sort((a, b) => a.displayOrder - b.displayOrder)
      .map((o) => ({ value: o.value, label: o.label, displayOrder: String(o.displayOrder) })),
    allowedLevelIds: definition?.allowedLevelIds ?? defaultLevelIds,
    isVisible: definition?.isVisible ?? true,
    isReadOnly: definition?.isReadOnly ?? false,
    isSecret: definition?.isSecret ?? false,
    isEncrypted: definition?.isEncrypted ?? false,
    dependsOnKey: text(definition?.dependsOnKey),
    dependsOnOperator: text(definition?.dependsOnOperator),
    dependsOnValue: text(definition?.dependsOnValue),
  };
}

const orNull = (v: string) => (v.trim() === '' ? null : v.trim());
const intOrNull = (v: string) => (v.trim() === '' ? null : Number(v.trim()));

/** The request body for the form. Call `definitionProblems` first: numbers are assumed valid. */
export function toDefinitionRequest(form: DefinitionForm): SettingDefinitionRequest {
  const dependsOnKey = orNull(form.dependsOnKey);
  return {
    key: form.key.trim(),
    dataType: form.dataType,
    defaultValue: orNull(form.defaultValue),
    groupId: orNull(form.groupId),
    displayName: form.displayName.trim(),
    description: orNull(form.description),
    placeholder: orNull(form.placeholder),
    category: orNull(form.category),
    displayOrder: intOrNull(form.displayOrder) ?? 0,
    isVisible: form.isVisible,
    isReadOnly: form.isReadOnly,
    allowMultiple: form.allowMultiple,
    isEncrypted: form.isEncrypted,
    isSecret: form.isSecret,
    isRequired: form.isRequired,
    minValue: orNull(form.minValue),
    maxValue: orNull(form.maxValue),
    minLength: intOrNull(form.minLength),
    maxLength: intOrNull(form.maxLength),
    regexPattern: orNull(form.regexPattern),
    validationMessage: orNull(form.validationMessage),
    // The operator and value only mean something with a key
    dependsOnKey,
    dependsOnOperator: dependsOnKey ? orNull(form.dependsOnOperator) : null,
    dependsOnValue: dependsOnKey ? orNull(form.dependsOnValue) : null,
    options: form.options
      .filter((o) => o.value.trim() !== '')
      .map((o, i) => ({
        value: o.value.trim(),
        label: o.label.trim() || o.value.trim(),
        displayOrder: intOrNull(o.displayOrder) ?? i,
        isDefault: false,
        parentOptionValue: null,
      })),
    allowedLevelIds: form.allowedLevelIds,
  };
}

const KEY_PATTERN = /^[A-Za-z0-9][A-Za-z0-9._-]{0,199}$/;
const isWhole = (v: string) => v.trim() === '' || /^-?\d+$/.test(v.trim());

/**
 * What stops the form from being saved, by field; empty when it can be sent. Only what the browser
 * can tell at once; the API answers the rest (a key that is taken, for one).
 */
export function definitionProblems(form: DefinitionForm): Partial<Record<keyof DefinitionForm, string>> {
  const problems: Partial<Record<keyof DefinitionForm, string>> = {};
  if (!KEY_PATTERN.test(form.key.trim())) {
    problems.key = 'Letters, digits, dots, dashes and underscores, starting with a letter or digit.';
  }
  if (form.displayName.trim() === '') {
    problems.displayName = 'A name is needed.';
  }
  if (!isWhole(form.displayOrder)) {
    problems.displayOrder = 'A whole number.';
  }
  for (const field of ['minLength', 'maxLength'] as const) {
    if (!isWhole(form[field]) || Number(form[field]) < 0) {
      problems[field] = 'A whole number, 0 or more.';
    }
  }
  if (!problems.minLength && !problems.maxLength && form.minLength.trim() && form.maxLength.trim() && Number(form.minLength) > Number(form.maxLength)) {
    problems.maxLength = 'At least the minimum length.';
  }
  if (form.regexPattern.trim() !== '') {
    try {
      new RegExp(form.regexPattern);
    } catch {
      problems.regexPattern = 'Not a valid pattern.';
    }
  }
  const values = form.options.map((o) => o.value.trim()).filter((v) => v !== '');
  if (new Set(values).size !== values.length) {
    problems.options = 'Each option needs its own value.';
  } else if (form.options.some((o) => !isWhole(o.displayOrder))) {
    problems.options = 'An option order is a whole number.';
  } else if (form.allowMultiple && values.length === 0) {
    problems.options = 'Several values at once needs options to pick from.';
  }
  if (form.dependsOnKey.trim() !== '' && form.dependsOnOperator.trim() === '') {
    problems.dependsOnOperator = 'Pick how the other setting is compared.';
  }
  return problems;
}
