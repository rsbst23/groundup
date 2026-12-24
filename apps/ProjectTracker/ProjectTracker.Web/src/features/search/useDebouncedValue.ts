import { useEffect, useState } from 'react';

/**
 * `value` after it has stopped changing for `delay` ms; a `delay` of 0 follows it at once. `delayFor` can choose the
 * wait from the new value (quick search does not wait for an issue key).
 */
export function useDebouncedValue<T>(value: T, delayFor: number | ((value: T) => number)): T {
  const [settled, setSettled] = useState(value);
  const delay = typeof delayFor === 'function' ? delayFor(value) : delayFor;
  useEffect(() => {
    // With no wait the value is returned below; the timer keeps `settled` in step for the next change
    const timer = setTimeout(() => setSettled(value), Math.max(delay, 0));
    return () => clearTimeout(timer);
  }, [value, delay]);
  return delay <= 0 ? value : settled;
}
