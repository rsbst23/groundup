/** The framework's one result type, as JSON (GroundUp.Core OperationResult<T>). */
export interface OperationResult<T> {
  data?: T | null;
  success: boolean;
  message: string;
  errors?: string[] | null;
  statusCode: number;
  errorCode?: string | null;
  /** The failures tied to request fields (GU-92); null when there are none. */
  fieldErrors?: FieldError[] | null;
}

/** One failure tied to a request field (GroundUp.Core FieldError): the field's path as the body names it. */
export interface FieldError {
  /** camelCase path, for example `email` or `options[0].value`; empty for a rule on the whole request. */
  field: string;
  message: string;
  /** For example `NotEmptyValidator`, or a custom code; null when none is known. */
  code: string | null;
}

/** True for a body shaped like an OperationResult: a boolean `success` and a numeric `statusCode`. */
export function isOperationResult(body: unknown): body is OperationResult<unknown> {
  return (
    typeof body === 'object' &&
    body !== null &&
    typeof (body as Record<string, unknown>).success === 'boolean' &&
    typeof (body as Record<string, unknown>).statusCode === 'number'
  );
}

/** Returns an OperationResult's `data`, or the body unchanged when it is not an OperationResult. */
export function unwrap(body: unknown): unknown {
  return isOperationResult(body) ? (body.data ?? null) : body;
}
