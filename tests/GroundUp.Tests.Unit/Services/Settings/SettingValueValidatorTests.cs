using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Enums;
using GroundUp.Services.Settings;

namespace GroundUp.Tests.Unit.Services.Settings;

/// <summary><see cref="SettingValueValidator"/> (GU-91): data type, options and multiple values.</summary>
public sealed class SettingValueValidatorTests
{
    private static SettingDefinitionDto Definition(SettingDataType dataType, bool allowMultiple = false, params string[] options)
        => new(
            Guid.NewGuid(), "demo.key", dataType, null, null, "Demo", null, null, null, 0,
            true, false, allowMultiple, false, false, false, null, null, null, null, null, null,
            null, null, null,
            [],
            options.Select((o, i) => new SettingOptionDto(Guid.NewGuid(), Guid.Empty, o, o, i, false, null)).ToList());

    [Theory]
    [InlineData(SettingDataType.String, "anything")]
    [InlineData(SettingDataType.Int, "-42")]
    [InlineData(SettingDataType.Long, "9000000000")]
    [InlineData(SettingDataType.Decimal, "3.25")]
    [InlineData(SettingDataType.Bool, "true")]
    [InlineData(SettingDataType.Bool, "False")]
    [InlineData(SettingDataType.Date, "2026-12-31")]
    [InlineData(SettingDataType.DateTime, "2026-12-31T09:30:00Z")]
    [InlineData(SettingDataType.DateTime, "2026-12-31T09:30+01:00")]
    [InlineData(SettingDataType.DateTime, "2026-12-31T09:30:00.1234567Z")]
    [InlineData(SettingDataType.Json, "{\"a\":[1,2]}")]
    public void Validate_ValueOfTheType_Null(SettingDataType dataType, string value)
        => Assert.Null(SettingValueValidator.Validate(Definition(dataType), value));

    [Theory]
    [InlineData(SettingDataType.Int, "1.5")]
    [InlineData(SettingDataType.Int, "99999999999")]
    [InlineData(SettingDataType.Long, "x")]
    [InlineData(SettingDataType.Decimal, "3,25")]
    [InlineData(SettingDataType.Bool, "1")]
    [InlineData(SettingDataType.Date, "2026-31-12")]
    [InlineData(SettingDataType.DateTime, "tomorrow")]
    [InlineData(SettingDataType.Json, "{")]
    public void Validate_ValueNotOfTheType_NamesTheSetting(SettingDataType dataType, string value)
        => Assert.Contains("'Demo'", SettingValueValidator.Validate(Definition(dataType), value));

    [Fact]
    public void Validate_NotAnOption_ListsTheOptions()
    {
        var error = SettingValueValidator.Validate(Definition(SettingDataType.String, false, "red", "green"), "blue");

        Assert.Contains("red, green", error);
        Assert.Null(SettingValueValidator.Validate(Definition(SettingDataType.String, false, "red", "green"), "red"));
    }

    [Theory]
    [InlineData("[\"email\",\"sms\"]", true)]
    [InlineData("[]", true)]
    [InlineData("[\"fax\"]", false)]
    [InlineData("email", false)]
    [InlineData("[1,2]", false)]
    [InlineData("[null]", false)]
    public void Validate_Multiple_JsonArrayOfOptions(string value, bool valid)
    {
        var error = SettingValueValidator.Validate(Definition(SettingDataType.String, true, "email", "sms", "push"), value);

        Assert.Equal(valid, error is null);
    }

    [Fact]
    public void Validate_MultipleNumbers_EachChecked()
    {
        var definition = Definition(SettingDataType.Int, allowMultiple: true);

        Assert.Null(SettingValueValidator.Validate(definition, "[\"1\",\"2\"]"));
        Assert.NotNull(SettingValueValidator.Validate(definition, "[\"1\",\"two\"]"));
    }
}
