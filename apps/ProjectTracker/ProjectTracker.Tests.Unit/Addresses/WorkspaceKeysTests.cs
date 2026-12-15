using System.Text.Json;
using FluentAssertions;
using ProjectTracker.Api;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Validators;

namespace ProjectTracker.Tests.Unit.Addresses;

/// <summary>
/// GU-117: workspace keys (the form, the suggestion from a name, a free one) and the web app's page
/// words, which must all be reserved as organization slugs.
/// </summary>
public sealed class WorkspaceKeysTests
{
    [Theory]
    [InlineData("Web Store", "WS")]
    [InlineData("Marketing", "MARK")]
    [InlineData("QA", "QA")]
    [InlineData("the big new project for the whole company team", "TBNPFTWCT")]
    [InlineData("2024 Plan", "PL")]
    [InlineData("Café Paris", "CP")]
    [InlineData("!!!", "PRJ")]
    [InlineData("", "PRJ")]
    public void Suggest_FromTheName(string name, string expected)
    {
        var key = WorkspaceKeys.Suggest(name);

        key.Should().Be(expected);
        WorkspaceKeys.IsValid(key).Should().BeTrue();
    }

    [Fact]
    public void Suggest_ElevenWords_TenInitials()
        => WorkspaceKeys.Suggest("a b c d e f g h i j k").Should().Be("ABCDEFGHIJ");

    [Fact]
    public void FirstFree_TakenKeys_TheNextNumber_WithinTenCharacters()
    {
        WorkspaceKeys.FirstFree("WS", new HashSet<string>()).Should().Be("WS");
        WorkspaceKeys.FirstFree("WS", new HashSet<string> { "WS", "WS2" }).Should().Be("WS3");
        WorkspaceKeys.FirstFree("ABCDEFGHIJ", new HashSet<string> { "ABCDEFGHIJ" }).Should().Be("ABCDEFGHI2");
    }

    [Theory]
    [InlineData("WEB", true)]
    [InlineData(" web ", true)]
    [InlineData("A1", true)]
    [InlineData("A", false)]
    [InlineData("1A", false)]
    [InlineData("WEB-1", false)]
    [InlineData("ABCDEFGHIJK", false)]
    public void IsValid_TheForm(string key, bool valid)
        => WorkspaceKeys.IsValid(key).Should().Be(valid);

    [Fact]
    public void Validator_AKeyOfTheWrongForm_Fails_NoKey_Passes()
    {
        var validator = new WorkspaceDtoValidator();

        validator.Validate(new WorkspaceDto { Name = "x", Key = "WEB-1" }).IsValid.Should().BeFalse();
        validator.Validate(new WorkspaceDto { Name = "x", Key = "WEB" }).IsValid.Should().BeTrue();
        validator.Validate(new WorkspaceDto { Name = "x" }).IsValid.Should().BeTrue("the service fills in the suggestion");
    }

    [Fact]
    public void PageWords_TheWebAppsWords_AreTheReservedOnes()
    {
        var json = JsonDocument.Parse(File.ReadAllText(PageWordsPath())).RootElement;
        var webWords = json.GetProperty("hostPages").EnumerateArray()
            .Concat(json.GetProperty("topLevel").EnumerateArray())
            .Select(w => w.GetString())
            .ToList();

        webWords.Should().BeEquivalentTo(ProjectTrackerAddresses.PageWords);
    }

    /// <summary><c>ProjectTracker.Web/src/routing/pageWords.json</c>, found from the test's output folder.</summary>
    private static string PageWordsPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "ProjectTracker.Web", "src", "routing", "pageWords.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("ProjectTracker.Web/src/routing/pageWords.json not found above the test output folder.");
    }
}
