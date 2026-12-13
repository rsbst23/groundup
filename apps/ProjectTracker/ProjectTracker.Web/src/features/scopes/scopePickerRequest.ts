/** Asks the app-wide scope picker dialog to open (from the top bar's CHANGE button). Kept in memory. */
let open = false;
const listeners = new Set<() => void>();

function publish(next: boolean): void {
  open = next;
  listeners.forEach((listener) => listener());
}

export function openScopePicker(): void {
  publish(true);
}

export function closeScopePicker(): void {
  publish(false);
}

export function subscribeScopePicker(listener: () => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function isScopePickerOpen(): boolean {
  return open;
}
