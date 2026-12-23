using System.Reflection;
using System.Text.RegularExpressions;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Permissions;
using ProjectTracker.Api.Permissions;

namespace ProjectTracker.Tests.Unit.Permissions;

/// <summary>
/// The web app's <c>PermissionKeys</c> (<c>src/features/access/permissions.ts</c>) are the API's keys
/// (GU-118): the same names, the same values, and nothing left over, so a key renamed or added in the
/// framework fails the build until the web app follows.
/// </summary>
public sealed partial class WebPermissionKeysTests
{
    [GeneratedRegex(@"^\s*(?<name>[A-Za-z]+):\s*'(?<key>[a-z][a-z0-9.\-]*)',?\s*$", RegexOptions.Multiline)]
    private static partial Regex Entry();

    private static Dictionary<string, string> WebKeys() => WebKeys("PermissionKeys");

    private static Dictionary<string, string> WebKeys(string objectName)
    {
        var text = File.ReadAllText(PermissionsFile());
        var start = text.IndexOf($"export const {objectName} = {{", StringComparison.Ordinal);
        var end = text.IndexOf("} as const;", start, StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, "the PermissionKeys object is in permissions.ts");
        end.Should().BeGreaterThan(start);
        return Entry().Matches(text[start..end]).ToDictionary(m => m.Groups["name"].Value, m => m.Groups["key"].Value);
    }

    private static Dictionary<string, string> ApiKeys()
        => typeof(PermissionKeysAuth).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f is { IsLiteral: true, FieldType.Name: "String" })
            .ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);

    [Fact]
    public void PermissionKeys_AreTheApisConstantsByNameAndValue()
        => WebKeys().Should().BeEquivalentTo(ApiKeys());

    [Fact]
    public void PermissionKeys_AreEveryDefinedPermission()
    {
        var defined = new PermissionCatalog([new AuthPermissionDefinitions(), new SettingsPermissionDefinitions(), new EventsPermissionDefinitions(), new AuditPermissionDefinitions(), new SecurityPermissionDefinitions()]).All.Select(d => d.Key);

        WebKeys().Values.Should().BeEquivalentTo(defined);
    }

    [Fact]
    public void ProjectPermissionKeys_AreTheAppsConstantsByNameAndValue()
    {
        var api = typeof(ProjectPermissionKeys).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f is { IsLiteral: true, FieldType.Name: "String" })
            .ToDictionary(f => f.Name, f => (string)f.GetRawConstantValue()!);
        WebKeys("ProjectPermissionKeys").Should().BeEquivalentTo(api);
    }

    [Fact]
    public void ProjectPermissionKeys_AreEveryDefinedProjectPermission()
        => WebKeys("ProjectPermissionKeys").Values.Should().BeEquivalentTo(new ProjectTrackerPermissionDefinitions().GetDefinitions().Select(d => d.Key));

    /// <summary><c>ProjectTracker.Web/src/features/access/permissions.ts</c>, found from the test's output folder.</summary>
    private static string PermissionsFile()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "ProjectTracker.Web", "src", "features", "access", "permissions.ts");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        throw new FileNotFoundException("ProjectTracker.Web/src/features/access/permissions.ts not found above the test output folder.");
    }
}
