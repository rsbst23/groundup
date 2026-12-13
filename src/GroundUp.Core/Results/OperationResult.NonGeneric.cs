namespace GroundUp.Core.Results;

/// <summary>
/// Non-generic result type for void operations (e.g., DeleteAsync) that carry
/// success/failure status without a data payload. Mirrors the factory methods
/// of <see cref="OperationResult{T}"/> without the generic parameter.
/// </summary>
public sealed class OperationResult
{
    /// <summary>
    /// Whether the operation succeeded.
    /// </summary>
    public bool Success { get; init; } = true;

    /// <summary>
    /// A human-readable message describing the result.
    /// </summary>
    public string Message { get; init; } = "Success";

    /// <summary>
    /// A list of error details when the operation fails. Null on success.
    /// </summary>
    public List<string>? Errors { get; init; }

    /// <summary>
    /// The HTTP status code associated with this result.
    /// </summary>
    public int StatusCode { get; init; } = 200;

    /// <summary>
    /// A machine-readable error code from <see cref="ErrorCodes"/>. Null on success.
    /// </summary>
    public string? ErrorCode { get; init; }

    /// <summary>
    /// The failures tied to request fields (GU-92), for a form to show under each field. Null when
    /// there are none; the same messages are also in <see cref="Errors"/>.
    /// </summary>
    public IReadOnlyList<FieldError>? FieldErrors { get; init; }

    /// <summary>
    /// Creates a successful result with an optional message.
    /// </summary>
    /// <param name="message">An optional success message.</param>
    /// <param name="statusCode">The HTTP status code. Defaults to 200.</param>
    /// <returns>A successful <see cref="OperationResult"/>.</returns>
    public static OperationResult Ok(string message = "Success", int statusCode = 200) =>
        new() { Success = true, Message = message, StatusCode = statusCode };

    /// <summary>
    /// Creates a failure result with the specified details.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="statusCode">The HTTP status code for this failure.</param>
    /// <param name="errorCode">An optional machine-readable error code.</param>
    /// <param name="errors">An optional list of detailed error messages.</param>
    /// <returns>A failed <see cref="OperationResult"/>.</returns>
    public static OperationResult Fail(string message, int statusCode, string? errorCode = null, List<string>? errors = null) =>
        new() { Success = false, Message = message, StatusCode = statusCode, ErrorCode = errorCode, Errors = errors };

    /// <summary>
    /// Creates a 404 Not Found failure result.
    /// </summary>
    /// <param name="message">An optional error message.</param>
    /// <returns>A 404 <see cref="OperationResult"/>.</returns>
    public static OperationResult NotFound(string message = "Item not found") =>
        Fail(message, 404, ErrorCodes.NotFound);

    /// <summary>
    /// Creates a 400 Bad Request failure result.
    /// </summary>
    /// <param name="message">A human-readable error message.</param>
    /// <param name="errors">An optional list of validation error details.</param>
    /// <returns>A 400 <see cref="OperationResult"/>.</returns>
    public static OperationResult BadRequest(string message, List<string>? errors = null) =>
        Fail(message, 400, ErrorCodes.ValidationFailed, errors);

    /// <summary>
    /// Creates a 401 Unauthorized failure result.
    /// </summary>
    /// <param name="message">An optional error message.</param>
    /// <returns>A 401 <see cref="OperationResult"/>.</returns>
    public static OperationResult Unauthorized(string message = "Unauthorized") =>
        Fail(message, 401, ErrorCodes.Unauthorized);

    /// <summary>
    /// Creates a 403 Forbidden failure result.
    /// </summary>
    /// <param name="message">An optional error message.</param>
    /// <returns>A 403 <see cref="OperationResult"/>.</returns>
    public static OperationResult Forbidden(string message = "Forbidden") =>
        Fail(message, 403, ErrorCodes.Forbidden);

    /// <summary>
    /// Creates a 400 validation failure with field errors (GU-92): <see cref="Errors"/> holds their
    /// messages, <see cref="FieldErrors"/> the fields.
    /// </summary>
    /// <param name="fieldErrors">The failures, one per field rule.</param>
    /// <param name="message">The overall message. Defaults to "Validation failed".</param>
    /// <returns>A 400 <see cref="OperationResult"/> with <see cref="ErrorCodes.ValidationFailed"/>.</returns>
    public static OperationResult ValidationFailed(IReadOnlyList<FieldError> fieldErrors, string message = "Validation failed") =>
        OperationResult<object>.ValidationFailed(fieldErrors, message).AsFailure();

    /// <summary>
    /// Creates a failure for one field from business logic (GU-92).
    /// </summary>
    /// <param name="field">The field's path as the request body names it (camelCase).</param>
    /// <param name="message">The message, also the result's message.</param>
    /// <param name="code">An optional machine-readable code for the field.</param>
    /// <param name="statusCode">The HTTP status code. Defaults to 400.</param>
    /// <param name="errorCode">The result's error code. Defaults to <see cref="ErrorCodes.ValidationFailed"/>.</param>
    /// <returns>A failed <see cref="OperationResult"/> with one field error.</returns>
    public static OperationResult FieldFailure(
        string field, string message, string? code = null, int statusCode = 400, string errorCode = ErrorCodes.ValidationFailed) =>
        OperationResult<object>.FieldFailure(field, message, code, statusCode, errorCode).AsFailure();

    /// <summary>
    /// This failure as a failure of a result with data, with the same status, codes, message, errors
    /// and field errors. Use it to pass on a failure instead of copying its properties.
    /// </summary>
    /// <typeparam name="T">The data type of the result to return.</typeparam>
    /// <returns>A failed <see cref="OperationResult{T}"/>.</returns>
    /// <exception cref="InvalidOperationException">This result is a success.</exception>
    public OperationResult<T> AsFailure<T>()
    {
        if (Success)
        {
            throw new InvalidOperationException("AsFailure was called on a successful result.");
        }

        return new()
        {
            Success = false, Message = Message, StatusCode = StatusCode, ErrorCode = ErrorCode, Errors = Errors, FieldErrors = FieldErrors,
        };
    }
}
