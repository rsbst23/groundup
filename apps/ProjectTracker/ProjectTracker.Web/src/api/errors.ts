import { isOperationResult, type FieldError } from './operationResult';

/** Every failed API call ends as one of these, whatever shape the response had. */
export class ApiError extends Error {
  /** HTTP status, or 0 when the API could not be reached. */
  readonly status: number;
  readonly errorCode: string | null;
  /** Validation and other detail messages, flattened. */
  readonly errors: string[];
  /** The failures tied to request fields (GU-92), for a form to show under each field. */
  readonly fieldErrors: FieldError[];
  readonly correlationId: string | null;
  /** The parsed response body (or its text), for debugging. */
  readonly body: unknown;

  constructor(init: {
    status: number;
    message: string;
    errorCode?: string | null;
    errors?: string[];
    fieldErrors?: FieldError[];
    correlationId?: string | null;
    body?: unknown;
  }) {
    super(init.message);
    this.name = 'ApiError';
    this.status = init.status;
    this.errorCode = init.errorCode ?? null;
    this.errors = init.errors ?? [];
    this.fieldErrors = init.fieldErrors ?? [];
    this.correlationId = init.correlationId ?? null;
    this.body = init.body ?? null;
  }
}

/** The organization needs a new sign-in (its own identity provider, or its maximum session length). */
export const REAUTH_REQUIRED = 'REAUTH_REQUIRED';
/** GU-112: the scope a request named does not exist, or the user may not open it (the API does not say which). */
export const SCOPE_NOT_FOUND = 'SCOPE_NOT_FOUND';
/** GU-112: the scope a request named is not `{levelKey}:{scopeId}`. */
export const INVALID_SCOPE = 'INVALID_SCOPE';

/** True when the API refused the scope a request named (GU-112). */
export function isScopeRefusal(error: unknown): error is ApiError {
  return (
    error instanceof ApiError &&
    (error.errorCode === SCOPE_NOT_FOUND || error.errorCode === INVALID_SCOPE || error.errorCode === REAUTH_REQUIRED)
  );
}

type JsonObject = Record<string, unknown>;

function isObject(value: unknown): value is JsonObject {
  return typeof value === 'object' && value !== null && !Array.isArray(value);
}

function stringOrNull(value: unknown): string | null {
  return typeof value === 'string' && value.length > 0 ? value : null;
}

/** ASP.NET Core ProblemDetails: `title` and `status`, optional `detail` and `errors` by field. */
function isProblemDetails(body: JsonObject): boolean {
  return typeof body.title === 'string' && typeof body.status === 'number';
}

function problemDetailsErrors(errors: unknown): string[] {
  if (!isObject(errors)) {
    return [];
  }
  return Object.entries(errors).flatMap(([field, messages]) =>
    (Array.isArray(messages) ? messages : [messages]).map((message) => `${field}: ${String(message)}`),
  );
}

/**
 * Turns a failed response into an ApiError. Reads, in order: OperationResult; the auth
 * controllers' `{ error, errorCode }`; the exception middleware's `{ message, errorCode,
 * correlationId }`; ProblemDetails; anything else gets a plain message from the status.
 * The correlation ID comes from the response header, or from the body when the header is missing.
 */
export function parseErrorBody(
  status: number,
  statusText: string,
  body: unknown,
  headerCorrelationId: string | null,
): ApiError {
  const bodyCorrelationId = isObject(body) ? stringOrNull(body.correlationId) : null;
  const correlationId = headerCorrelationId ?? bodyCorrelationId;
  const fallbackMessage = `HTTP ${status}${statusText ? ` ${statusText}` : ''}`;

  if (isOperationResult(body)) {
    return new ApiError({
      status,
      message: stringOrNull(body.message) ?? fallbackMessage,
      errorCode: body.errorCode ?? null,
      errors: body.errors ?? [],
      fieldErrors: toFieldErrors(body.fieldErrors),
      correlationId,
      body,
    });
  }

  if (isObject(body)) {
    const error = stringOrNull(body.error);
    if (error) {
      return new ApiError({ status, message: error, errorCode: stringOrNull(body.errorCode), correlationId, body });
    }

    const message = stringOrNull(body.message);
    if (message) {
      return new ApiError({ status, message, errorCode: stringOrNull(body.errorCode), correlationId, body });
    }

    if (isProblemDetails(body)) {
      return new ApiError({
        status,
        message: stringOrNull(body.detail) ?? stringOrNull(body.title) ?? fallbackMessage,
        errors: problemDetailsErrors(body.errors),
        correlationId,
        body,
      });
    }
  }

  return new ApiError({ status, message: fallbackMessage, correlationId, body });
}

/** The body's field errors, keeping only well-formed entries. */
function toFieldErrors(value: unknown): FieldError[] {
  if (!Array.isArray(value)) {
    return [];
  }
  return value.flatMap((entry) =>
    isObject(entry) && typeof entry.field === 'string' && typeof entry.message === 'string'
      ? [{ field: entry.field, message: entry.message, code: stringOrNull(entry.code) }]
      : [],
  );
}

/**
 * The field errors of a failed call for a form (GU-92): the first message for each of `fields`,
 * and the field errors no field of the form takes (to show above the form). Not an ApiError, or no
 * field errors: nothing placed, nothing left.
 */
export function fieldErrorsFor<F extends string>(
  error: unknown,
  fields: readonly F[],
): { byField: Partial<Record<F, string>>; rest: FieldError[] } {
  const byField: Partial<Record<F, string>> = {};
  const rest: FieldError[] = [];
  if (!(error instanceof ApiError)) {
    return { byField, rest };
  }
  const known = new Set<string>(fields);
  for (const fieldError of error.fieldErrors) {
    if (known.has(fieldError.field)) {
      const field = fieldError.field as F;
      byField[field] ??= fieldError.message;
    } else {
      rest.push(fieldError);
    }
  }
  return { byField, rest };
}
