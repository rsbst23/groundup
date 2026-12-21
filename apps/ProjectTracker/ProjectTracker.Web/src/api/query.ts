/**
 * Appends the defined values as a query string (URL-encoded); undefined values are left out. An array repeats
 * the key once per item (`multiValueFilters[status]=0&multiValueFilters[status]=1`).
 */
export function withQuery(path: string, query: Record<string, string | number | readonly string[] | undefined>): string {
  const params = new URLSearchParams();
  for (const [key, value] of Object.entries(query)) {
    if (Array.isArray(value)) {
      for (const item of value) {
        params.append(key, item);
      }
    } else if (value !== undefined) {
      params.set(key, String(value));
    }
  }
  const text = params.toString();
  return text ? `${path}?${text}` : path;
}

/** A path segment, encoded (ids and tokens from the API or the URL). */
export function segment(value: string): string {
  return encodeURIComponent(value);
}
