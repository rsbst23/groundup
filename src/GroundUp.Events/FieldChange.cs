using System.Text.Json;

namespace GroundUp.Events;

/// <summary>One changed field of an updated record (GU-125), as the API names it, with its value before and after.</summary>
/// <param name="Field">The field's name, camelCase (<c>priority</c>).</param>
/// <param name="OldValue">The value before, as JSON (null when it had none).</param>
/// <param name="NewValue">The value after, as JSON (null when it has none).</param>
public sealed record FieldChange(string Field, JsonElement? OldValue, JsonElement? NewValue);