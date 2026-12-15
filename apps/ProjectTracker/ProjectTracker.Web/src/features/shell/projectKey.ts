/** The form of a project key, as the API checks it (Project Tracker's WorkspaceKeys.Pattern, GU-117). */
export const KEY_PATTERN = /^[A-Z][A-Z0-9]{1,9}$/;

/** What the key field says about the key typed (null when it is fine). */
export function keyProblem(key: string): string | null {
  if (key === '') {
    return 'A key is needed';
  }
  return KEY_PATTERN.test(key) ? null : '2 to 10 characters, A to Z and 0 to 9, starting with a letter';
}