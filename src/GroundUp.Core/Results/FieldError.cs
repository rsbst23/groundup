namespace GroundUp.Core.Results;

/// <summary>
/// One failure tied to a field of the request (GU-92), so a form can show it under that field.
/// </summary>
/// <param name="Field">
/// The field's path as the request body names it, camelCase per segment (<c>email</c>,
/// <c>options[0].value</c>); empty for a rule on the whole request.
/// </param>
/// <param name="Message">The human-readable message.</param>
/// <param name="Code">
/// A machine-readable code (a validator's name such as <c>NotEmptyValidator</c>, or a custom code);
/// null when none is known.
/// </param>
public sealed record FieldError(string Field, string Message, string? Code);
