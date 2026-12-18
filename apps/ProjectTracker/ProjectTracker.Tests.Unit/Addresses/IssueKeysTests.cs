using FluentAssertions;
using ProjectTracker.Api.Entities;

namespace ProjectTracker.Tests.Unit.Addresses;

/// <summary><see cref="IssueKeys"/> (GU-92): splitting <c>WEB-12</c> and reading a list search as a number (G7).</summary>
public sealed class IssueKeysTests
{
    [Theory]
    [InlineData("WEB-12", "WEB", 12)]
    [InlineData("web-12", "WEB", 12)]
    [InlineData(" Ab1-1 ", "AB1", 1)]
    [InlineData("ABCDEFGHIJ-999999999", "ABCDEFGHIJ", 999_999_999)]
    public void TryParse_AKey_GivesTheProjectKeyInUpperCaseAndTheNumber(string key, string projectKey, int number)
    {
        IssueKeys.TryParse(key, out var parsedKey, out var parsedNumber).Should().BeTrue();
        parsedKey.Should().Be(projectKey);
        parsedNumber.Should().Be(number);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("WEB")]
    [InlineData("12")]
    [InlineData("WEB-")]
    [InlineData("WEB-0")]
    [InlineData("WEB--1")]
    [InlineData("WEB-1.5")]
    [InlineData("W-1")]
    [InlineData("1WEB-1")]
    [InlineData("ABCDEFGHIJK-1")]
    [InlineData("WEB-1234567890")]
    [InlineData("WE B-1")]
    public void TryParse_AnythingElse_IsFalse(string? key)
        => IssueKeys.TryParse(key, out _, out _).Should().BeFalse();

    [Fact]
    public void Format_JoinsTheProjectKeyAndTheNumber()
        => IssueKeys.Format("WEB", 12).Should().Be("WEB-12");

    [Theory]
    [InlineData("WEB-12", 12)]
    [InlineData("other-7", 7)]
    [InlineData("12", 12)]
    [InlineData(" 3 ", 3)]
    public void SearchedNumber_AKeyOrANumber_IsTheNumber(string term, int number)
        => IssueKeys.SearchedNumber(term).Should().Be(number);

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("login")]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("12 pages")]
    [InlineData("99999999999")]
    public void SearchedNumber_OtherText_IsNull(string? term)
        => IssueKeys.SearchedNumber(term).Should().BeNull();
}
