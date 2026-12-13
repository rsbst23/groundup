using System.Globalization;
using System.Text.Json;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Enums;

namespace GroundUp.Services.Settings;

/// <summary>
/// Checks a value against its definition's data type, options and "multiple values" before it is
/// stored (GU-91), so every stored value can be read back as its type. Parsing follows
/// <see cref="SettingValueConverter"/>: invariant culture; Bool <c>true</c>/<c>false</c> (any case); Date
/// <c>yyyy-MM-dd</c>; DateTime ISO 8601; Json must parse. With <c>AllowMultiple</c> the value is a
/// JSON array of strings, each checked as one value.
/// </summary>
internal static class SettingValueValidator
{
    /// <summary>The error to return, or null when the value fits the definition.</summary>
    /// <param name="definition">The setting's definition.</param>
    /// <param name="value">The value to store (not empty).</param>
    public static string? Validate(SettingDefinitionDto definition, string value)
    {
        if (!definition.AllowMultiple)
        {
            return ValidateOne(definition, value);
        }

        string[]? items;
        try
        {
            items = JsonSerializer.Deserialize<string[]>(value);
        }
        catch (JsonException)
        {
            items = null;
        }

        if (items is null)
        {
            return $"'{definition.DisplayName}' takes several values: a JSON array of strings, for example [\"a\",\"b\"].";
        }

        foreach (var item in items)
        {
            if (item is null)
            {
                return $"'{definition.DisplayName}' cannot contain an empty value.";
            }

            if (ValidateOne(definition, item) is { } error)
            {
                return error;
            }
        }

        return null;
    }

    private static string? ValidateOne(SettingDefinitionDto definition, string value)
    {
        if (definition.Options.Count > 0 && !definition.Options.Any(o => o.Value == value))
        {
            var allowed = string.Join(", ", definition.Options.Select(o => o.Value));
            return $"'{value}' is not an option of '{definition.DisplayName}'. Options: {allowed}.";
        }

        return ParsesAs(definition.DataType, value)
            ? null
            : $"'{definition.DisplayName}' must be {Describe(definition.DataType)}.";
    }

    /// <summary>Whether <paramref name="value"/> parses as <paramref name="dataType"/>, as the reads parse it.</summary>
    internal static bool ParsesAs(SettingDataType dataType, string value) => dataType switch
    {
        SettingDataType.String => true,
        SettingDataType.Int => int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        SettingDataType.Long => long.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out _),
        // No thousands separators: '3,25' is a mistake for 3.25, not 325
        SettingDataType.Decimal => decimal.TryParse(value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out _),
        SettingDataType.Bool => bool.TryParse(value, out _),
        SettingDataType.Date => DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _),
        SettingDataType.DateTime => SettingValueConverter.TryParseDateTime(value, out _),
        SettingDataType.Json => IsJson(value),
        _ => false
    };

    private static bool IsJson(string value)
    {
        try
        {
            using var _ = JsonDocument.Parse(value);
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static string Describe(SettingDataType dataType) => dataType switch
    {
        SettingDataType.Int => "a whole number",
        SettingDataType.Long => "a whole number",
        SettingDataType.Decimal => "a number (with a dot for decimals)",
        SettingDataType.Bool => "true or false",
        SettingDataType.Date => "a date (yyyy-MM-dd)",
        SettingDataType.DateTime => "a date and time (ISO 8601, for example 2026-12-31T09:30:00Z)",
        SettingDataType.Json => "valid JSON",
        _ => $"a {dataType} value"
    };
}
