using FluentAssertions;
using GroundUp.Services.Settings;

namespace GroundUp.Tests.Unit.Services.Settings;

/// <summary>A secret is masked when it holds something, and left as it is when empty or null (it is not set).</summary>
public sealed class SettingValueReaderMaskTests
{
    [Theory]
    [InlineData("value", SettingValueReader.SecretMask)]
    [InlineData(" ", SettingValueReader.SecretMask)]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void Mask_Value_IsMaskedOnlyWhenItHoldsSomething(string? value, string? expected)
        => SettingValueReader.Mask(value).Should().Be(expected);
}