import { z } from 'zod';

/**
 * Column filters for the shared list (GU-92B). A list's filters are data, defined once in a module that both
 * its route (for the address schema) and its page (for its columns) import. Each filter is one readable
 * parameter in the address (`?status=0,1&assignee=none,me&due=2027-01-01..2027-01-31&flagged=true`), turned
 * into the API's `FilterParams` in one place, {@link filterQuery}; the filtering itself runs in the API's
 * base repositories.
 */

/** An option of a several-values filter: the value the API takes and its label. */
export interface FilterOption {
  value: string;
  label: string;
}

interface FilterBase {
  /** The address parameter, for example `assignee`. */
  param: string;
  /** The API's field, for example `assigneeId`. */
  field: string;
  /** The column's label, used in the chip ("Assignee: …"). */
  label: string;
}

/** Several values, ticked from a fixed list (an enum). */
export interface ValuesFilter extends FilterBase {
  kind: 'values';
  options: readonly FilterOption[];
}

/** Text the field contains. */
export interface ContainsFilter extends FilterBase {
  kind: 'contains';
}

/** A range of days: `date` is a day (sent as it is), `timestamp` an instant (the person's own days, sent as UTC). */
export interface RangeFilter extends FilterBase {
  kind: 'range';
  type: 'date' | 'timestamp';
}

/** On or off, with the column's words for each ("Flagged", "Not flagged"). */
export interface FlagFilter extends FilterBase {
  kind: 'flag';
  yes: string;
  no: string;
}

/** People of a scope, plus Unassigned (`none`) and Me (`me`); the page supplies the people. */
export interface MemberFilter extends FilterBase {
  kind: 'member';
}

/**
 * Items of a list the page supplies (a project's areas, GU-40), plus none (`none`, with the column's word for it,
 * "No area"). Values are the items' ids.
 */
export interface ChoiceFilter extends FilterBase {
  kind: 'choice';
  none: string;
}

export type ListFilter = ValuesFilter | ContainsFilter | RangeFilter | FlagFilter | MemberFilter | ChoiceFilter;

/** A day range; either end may be missing. Days are `yyyy-mm-dd`. */
export interface RangeValue {
  from?: string;
  to?: string;
}

/** A filter's value: several values or people (`string[]`), text, a range, or on/off. */
export type FilterValue = string[] | string | RangeValue | boolean;

/** The active filters of a view, by address parameter. */
export type FilterValues = Record<string, FilterValue>;

/** The member filter's word for "no one". */
export const UNASSIGNED = 'none';
/** The choice filter's word for "none of them". */
export const NONE = 'none';
/** The member filter's word for the viewer. */
export const ME = 'me';

const DAY = /^\d{4}-\d{2}-\d{2}$/;
const GUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;
const MAX_TEXT = 200;
const MAX_PEOPLE = 20;

/** A real calendar day (not `2027-02-31`). */
function isDay(value: string): boolean {
  if (!DAY.test(value)) {
    return false;
  }
  const [year, month, day] = value.split('-').map(Number) as [number, number, number];
  const date = new Date(year, month - 1, day);
  return date.getFullYear() === year && date.getMonth() === month - 1 && date.getDate() === day;
}

/** The items of a list value: the router hands `1` as a number, `0,1` as text. */
function items(raw: unknown): string[] {
  if (typeof raw === 'number') {
    return [String(raw)];
  }
  if (typeof raw === 'string') {
    return raw.split(',').map((part) => part.trim()).filter((part) => part.length > 0);
  }
  if (Array.isArray(raw)) {
    return raw.filter((part): part is string | number => typeof part === 'string' || typeof part === 'number').map(String);
  }
  return [];
}

/** A filter's value from the address, or undefined when it is missing or invalid (an old link still opens). */
export function parseFilter(filter: ListFilter, raw: unknown): FilterValue | undefined {
  switch (filter.kind) {
    case 'values': {
      const allowed = new Set(filter.options.map((option) => option.value));
      const values = [...new Set(items(raw).filter((value) => allowed.has(value)))];
      return values.length > 0 ? values : undefined;
    }
    case 'contains': {
      const text = typeof raw === 'number' ? String(raw) : typeof raw === 'string' ? raw.trim() : '';
      return text.length > 0 && text.length <= MAX_TEXT ? text : undefined;
    }
    case 'range': {
      if (typeof raw !== 'string') {
        return undefined;
      }
      const [from = '', to = '', ...rest] = raw.split('..');
      if (rest.length > 0 || !raw.includes('..') || (from && !isDay(from)) || (to && !isDay(to)) || (!from && !to)) {
        return undefined;
      }
      return { ...(from ? { from } : {}), ...(to ? { to } : {}) };
    }
    case 'flag':
      return raw === true || raw === 'true' ? true : raw === false || raw === 'false' ? false : undefined;
    case 'member': {
      const people = [...new Set(items(raw).map((value) => value.toLowerCase()))];
      const valid = people.every((value) => value === UNASSIGNED || value === ME || GUID.test(value));
      return valid && people.length > 0 && people.length <= MAX_PEOPLE ? people : undefined;
    }
    case 'choice': {
      const chosen = [...new Set(items(raw).map((value) => value.toLowerCase()))];
      const valid = chosen.every((value) => value === NONE || GUID.test(value));
      return valid && chosen.length > 0 && chosen.length <= MAX_PEOPLE ? chosen : undefined;
    }
  }
}

/**
 * A filter's value as it goes in the address: readable text, a number for a single numeric value (the router
 * would quote the text `1`), a boolean for on/off. Undefined for an empty value, so it is left out.
 */
export function formatFilter(filter: ListFilter, value: FilterValue | undefined): string | number | boolean | undefined {
  if (value === undefined) {
    return undefined;
  }
  switch (filter.kind) {
    case 'values':
    case 'member':
    case 'choice': {
      const values = Array.isArray(value) ? value : [];
      if (values.length === 0) {
        return undefined;
      }
      return values.length === 1 && /^\d{1,9}$/.test(values[0]!) ? Number(values[0]) : values.join(',');
    }
    case 'contains':
      return typeof value === 'string' && value.trim() ? value.trim() : undefined;
    case 'range': {
      const range = value as RangeValue;
      return range.from || range.to ? `${range.from ?? ''}..${range.to ?? ''}` : undefined;
    }
    case 'flag':
      return typeof value === 'boolean' ? value : undefined;
  }
}

/** A filter's entry in the search schema: its value in readable form, or undefined. */
export type FilterSearchEntry = z.ZodOptional<z.ZodType<string | number | boolean | undefined>>;

/** The search schema's entries of a list's filters, one per `param` (typed by the params of a `const` list). */
export type FilterSearchShape<F extends readonly ListFilter[]> = { [K in F[number]['param']]: FilterSearchEntry };

/** The search schema's entries for a list's filters: each keeps a valid value in its readable form, drops the rest. */
export function filterSearchShape<const F extends readonly ListFilter[]>(filters: F): FilterSearchShape<F> {
  return Object.fromEntries(
    filters.map((filter) => [
      filter.param,
      z.unknown().transform((raw) => formatFilter(filter, parseFilter(filter, raw))).optional(),
    ]),
  ) as unknown as FilterSearchShape<F>;
}

/** The active filters of a list from its validated search params. */
export function readFilters(filters: readonly ListFilter[], search: Record<string, unknown>): FilterValues {
  const values: FilterValues = {};
  for (const filter of filters) {
    const value = parseFilter(filter, search[filter.param]);
    if (value !== undefined) {
      values[filter.param] = value;
    }
  }
  return values;
}

/** The search params for the active filters (an empty filter is left out). */
export function writeFilters(filters: readonly ListFilter[], values: FilterValues | undefined): Record<string, string | number | boolean | undefined> {
  return Object.fromEntries(filters.map((filter) => [filter.param, formatFilter(filter, values?.[filter.param])]));
}

/** Whether a filter has a value. */
export function isActive(value: FilterValue | undefined): boolean {
  if (value === undefined) {
    return false;
  }
  if (Array.isArray(value)) {
    return value.length > 0;
  }
  if (typeof value === 'object') {
    return Boolean(value.from || value.to);
  }
  return typeof value === 'boolean' || value.trim().length > 0;
}

/** The start (`end` false) or the last millisecond (`end` true) of a day in the person's own time zone, as UTC. */
function localDayInstant(day: string, end: boolean): string {
  const [year, month, date] = day.split('-').map(Number) as [number, number, number];
  return (end ? new Date(year, month - 1, date, 23, 59, 59, 999) : new Date(year, month - 1, date)).toISOString();
}

/** What {@link filterQuery} needs beyond the filters: the viewer, for `me`. */
export interface FilterContext {
  userId?: string;
}

/**
 * The active filters as the API's `FilterParams` query, one `[key, value]` pair each (repeated keys for several
 * values): several values and people as `multiValueFilters` (`none` as an empty value, `me` as the viewer, or
 * dropped without one), choices like people (`none` as an empty value), contains as `containsFilters`, a range as
 * `minFilters`/`maxFilters`, on/off as `filters`.
 */
export function filterQuery(filters: readonly ListFilter[], values: FilterValues | undefined, context: FilterContext = {}): [string, string][] {
  const pairs: [string, string][] = [];
  for (const filter of filters) {
    const value = values?.[filter.param];
    if (!isActive(value)) {
      continue;
    }
    switch (filter.kind) {
      case 'values':
        for (const item of value as string[]) {
          pairs.push([`multiValueFilters[${filter.field}]`, item]);
        }
        break;
      case 'member': {
        const people = (value as string[])
          .map((item) => (item === UNASSIGNED ? '' : item === ME ? context.userId : item))
          .filter((item): item is string => item !== undefined);
        for (const item of people) {
          pairs.push([`multiValueFilters[${filter.field}]`, item]);
        }
        break;
      }
      case 'choice':
        for (const item of value as string[]) {
          pairs.push([`multiValueFilters[${filter.field}]`, item === NONE ? '' : item]);
        }
        break;
      case 'contains':
        pairs.push([`containsFilters[${filter.field}]`, (value as string).trim()]);
        break;
      case 'range': {
        const { from, to } = value as RangeValue;
        const timestamp = filter.type === 'timestamp';
        if (from) {
          pairs.push([`minFilters[${filter.field}]`, timestamp ? localDayInstant(from, false) : from]);
        }
        if (to) {
          pairs.push([`maxFilters[${filter.field}]`, timestamp ? localDayInstant(to, true) : to]);
        }
        break;
      }
      case 'flag':
        pairs.push([`filters[${filter.field}]`, String(value)]);
        break;
    }
  }
  return pairs;
}

/** A day as the person reads it ("Jan 1, 2027"). */
function dayText(day: string, locale?: string): string {
  const [year, month, date] = day.split('-').map(Number) as [number, number, number];
  return new Intl.DateTimeFormat(locale, { month: 'short', day: 'numeric', year: 'numeric' }).format(new Date(year, month - 1, date));
}

/** The text of an active filter's chip: the column's label and the value in words. */
export function chipText(filter: ListFilter, value: FilterValue, names: ReadonlyMap<string, string> = new Map(), locale?: string): string {
  switch (filter.kind) {
    case 'values': {
      const labels = new Map(filter.options.map((option) => [option.value, option.label]));
      return `${filter.label}: ${(value as string[]).map((item) => labels.get(item) ?? item).join(', ')}`;
    }
    case 'member': {
      const people = (value as string[]).map((item) =>
        item === UNASSIGNED ? 'Unassigned' : item === ME ? 'Me' : (names.get(item) ?? 'Someone removed'),
      );
      return `${filter.label}: ${people.join(', ')}`;
    }
    case 'choice': {
      const chosen = (value as string[]).map((item) => (item === NONE ? filter.none : (names.get(item) ?? 'Removed')));
      return `${filter.label}: ${chosen.join(', ')}`;
    }
    case 'contains':
      return `${filter.label}: "${value as string}"`;
    case 'range': {
      const { from, to } = value as RangeValue;
      if (from && to) {
        const format = new Intl.DateTimeFormat(locale, { month: 'short', day: 'numeric', year: 'numeric' });
        const [fy, fm, fd] = from.split('-').map(Number) as [number, number, number];
        const [ty, tm, td] = to.split('-').map(Number) as [number, number, number];
        return `${filter.label}: ${format.formatRange(new Date(fy, fm - 1, fd), new Date(ty, tm - 1, td))}`;
      }
      return from ? `${filter.label}: from ${dayText(from, locale)}` : `${filter.label}: until ${dayText(to!, locale)}`;
    }
    case 'flag':
      return `${filter.label}: ${value ? filter.yes : filter.no}`;
  }
}

/** The note shown when the API returned fewer rows per page than the address asked for (its cap), else undefined. */
export function capMessage(asked: number | undefined, used: number | undefined): string | undefined {
  return asked !== undefined && used !== undefined && used < asked ? `At most ${used} per page.` : undefined;
}
