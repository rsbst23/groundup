using System.Text.Json;
using FluentValidation.Results;
using GroundUp.Core.Results;

namespace GroundUp.Services.Validation;

/// <summary>
/// Turns a FluentValidation result into GroundUp's failure with field errors (GU-92). Every GroundUp
/// service that validates uses these, so each failure names its field and code.
/// </summary>
public static class ValidationResultExtensions
{
    /// <summary>The default message of a validation failure.</summary>
    public const string DefaultMessage = "Validation failed";

    /// <summary>
    /// The failures as field errors: the property path in camelCase per segment (<c>Options[0].Value</c>
    /// becomes <c>options[0].value</c>), the failure's error code (a validator's name such as
    /// <c>NotEmptyValidator</c>, or the rule's <c>WithErrorCode</c>).
    /// </summary>
    /// <param name="result">A validation result.</param>
    /// <returns>One field error per failure, in order; empty when the result is valid.</returns>
    public static IReadOnlyList<FieldError> ToFieldErrors(this ValidationResult result)
        => result.Errors
            .Select(e => new FieldError(ToFieldPath(e.PropertyName), e.ErrorMessage, string.IsNullOrEmpty(e.ErrorCode) ? null : e.ErrorCode))
            .ToList();

    /// <summary>A 400 <c>VALIDATION_FAILED</c> result with the messages and the field errors.</summary>
    /// <typeparam name="T">The data type of the result.</typeparam>
    /// <param name="result">A failed validation result.</param>
    /// <param name="message">The overall message; defaults to <see cref="DefaultMessage"/>.</param>
    public static OperationResult<T> ToFailure<T>(this ValidationResult result, string? message = null)
        => OperationResult<T>.ValidationFailed(result.ToFieldErrors(), message ?? DefaultMessage);

    /// <summary>A 400 <c>VALIDATION_FAILED</c> result with the messages and the field errors.</summary>
    /// <param name="result">A failed validation result.</param>
    /// <param name="message">The overall message; defaults to <see cref="DefaultMessage"/>.</param>
    public static OperationResult ToFailure(this ValidationResult result, string? message = null)
        => OperationResult.ValidationFailed(result.ToFieldErrors(), message ?? DefaultMessage);

    /// <summary>
    /// A property path as the JSON body names it: each dot segment in camelCase as System.Text.Json
    /// writes it (<c>Customer.Email</c> to <c>customer.email</c>, <c>Options[0].Value</c> to
    /// <c>options[0].value</c>, <c>URLValue</c> to <c>urlValue</c>).
    /// </summary>
    /// <param name="propertyName">FluentValidation's property name; empty for a rule on the whole object.</param>
    public static string ToFieldPath(string? propertyName)
    {
        if (string.IsNullOrEmpty(propertyName))
        {
            return string.Empty;
        }

        // The same policy as the JSON body (ASP.NET's default), so the path matches the request's names;
        // an index suffix ([0]) is kept as it is
        var segments = propertyName.Split('.');
        for (var i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            var bracket = segment.IndexOf('[');
            var name = bracket < 0 ? segment : segment[..bracket];
            segments[i] = JsonNamingPolicy.CamelCase.ConvertName(name) + (bracket < 0 ? string.Empty : segment[bracket..]);
        }

        return string.Join('.', segments);
    }
}
