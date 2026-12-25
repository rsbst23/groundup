/** When something was viewed, as "Viewed 5 minutes ago" (Requirement 6.2), with the browser's own wording. */
const UNITS: [Intl.RelativeTimeFormatUnit, number][] = [
  ['year', 365 * 24 * 60 * 60 * 1000],
  ['month', 30 * 24 * 60 * 60 * 1000],
  ['week', 7 * 24 * 60 * 60 * 1000],
  ['day', 24 * 60 * 60 * 1000],
  ['hour', 60 * 60 * 1000],
  ['minute', 60 * 1000],
];

/**
 * How long ago `viewedAt` (ms since 1970) was, before `now`: "just now" under a minute, then minutes, hours, days, weeks,
 * months and years ("5 minutes ago", "yesterday"). 0 is an entry kept before times were: "earlier".
 */
export function timeAgo(viewedAt: number, now: number, locale?: string): string {
  if (viewedAt <= 0) {
    return 'earlier';
  }
  const elapsed = Math.max(0, now - viewedAt);
  const format = new Intl.RelativeTimeFormat(locale, { numeric: 'auto' });
  for (const [unit, size] of UNITS) {
    if (elapsed >= size) {
      return format.format(-Math.floor(elapsed / size), unit);
    }
  }
  return 'just now';
}

/** "Viewed {time ago}". */
export function viewedText(viewedAt: number, now: number, locale?: string): string {
  return `Viewed ${timeAgo(viewedAt, now, locale)}`;
}
