using System.Reflection;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Permissions;

namespace GroundUp.Tests.Unit.Auth.Permissions;

/// <summary>
/// The build-failing checks on GroundUp's own permissions (GU-118): every definition follows the
/// convention and has its texts, and the 35 keys with their access levels are the reviewed table (GU-69 part 2 added the
/// two sign-in keys, GU-125 the two events keys, GU-39 the audit key).
/// </summary>
public sealed class FrameworkPermissionDefinitionsTests
{
    private static readonly Lazy<PermissionScan> Scan = new(() =>
        PermissionProviderScanner.Scan(
            Assembly.GetExecutingAssembly().GetReferencedAssemblies()
                .Where(n => n.Name!.StartsWith("GroundUp.", StringComparison.Ordinal))
                .Select(Assembly.Load)));

    private static IReadOnlyList<PermissionDefinition> All => new PermissionCatalog(Scan.Value.Providers).All;

    [Fact]
    public void EveryProviderOfGroundUp_FollowsTheConventionAndHasItsTexts()
        => Scan.Value.Problems.Should().BeEmpty();

    [Fact]
    public void Scan_FindsTheFrameworksProvidersWithoutAnyoneListingThem()
        => Scan.Value.Providers.Select(p => p.GetType()).Should().BeEquivalentTo([typeof(AuthPermissionDefinitions), typeof(SettingsPermissionDefinitions), typeof(EventsPermissionDefinitions), typeof(AuditPermissionDefinitions), typeof(SecurityPermissionDefinitions)]);

    [Fact]
    public void Catalogue_HasThirtyNineKeys()
        => All.Should().HaveCount(39);

    /// <summary>The reviewed table: every key and its access level (requirements, "The mapping").</summary>
    public static TheoryData<string, PermissionAccessLevel> KeysAndLevels => new()
    {
        { "auth.roles.read", PermissionAccessLevel.Read },
        { "auth.roles.create", PermissionAccessLevel.Write },
        { "auth.roles.update", PermissionAccessLevel.Write },
        { "auth.roles.delete", PermissionAccessLevel.Write },
        { "auth.roles.assign", PermissionAccessLevel.PermissionsManagement },
        { "auth.role-policies.create", PermissionAccessLevel.PermissionsManagement },
        { "auth.role-policies.delete", PermissionAccessLevel.PermissionsManagement },
        { "auth.members.read", PermissionAccessLevel.Read },
        { "auth.members.create", PermissionAccessLevel.Write },
        { "auth.members.delete", PermissionAccessLevel.Write },
        { "auth.invitations.read", PermissionAccessLevel.Read },
        { "auth.invitations.create", PermissionAccessLevel.Write },
        { "auth.invitations.update", PermissionAccessLevel.Write },
        { "auth.invitations.revoke", PermissionAccessLevel.Write },
        { "auth.joinlinks.read", PermissionAccessLevel.Read },
        { "auth.joinlinks.create", PermissionAccessLevel.Write },
        { "auth.joinlinks.update", PermissionAccessLevel.Write },
        { "auth.joinlinks.revoke", PermissionAccessLevel.Write },
        { "auth.scopes.delegate", PermissionAccessLevel.PermissionsManagement },
        { "auth.policies.read", PermissionAccessLevel.Read },
        { "auth.policies.create", PermissionAccessLevel.PermissionsManagement },
        { "auth.policies.update", PermissionAccessLevel.PermissionsManagement },
        { "auth.policies.delete", PermissionAccessLevel.PermissionsManagement },
        { "auth.permissions.read", PermissionAccessLevel.Read },
        { "auth.sign-in.read", PermissionAccessLevel.Read },
        { "auth.sign-in.update", PermissionAccessLevel.PermissionsManagement },
        { "settings.read", PermissionAccessLevel.Read },
        { "settings.update", PermissionAccessLevel.Write },
        { "settings.delete", PermissionAccessLevel.Write },
        { "settings.below.read", PermissionAccessLevel.Read },
        { "settings.below.update", PermissionAccessLevel.Write },
        { "settings.below.delete", PermissionAccessLevel.Write },
        { "events.read", PermissionAccessLevel.Read },
        { "events.retry", PermissionAccessLevel.Write },
        { "audit.read", PermissionAccessLevel.Read },
        { "security.grants.read", PermissionAccessLevel.Read },
        { "security.grants.create", PermissionAccessLevel.PermissionsManagement },
        { "security.grants.delete", PermissionAccessLevel.PermissionsManagement },
        { "security.grants.apply", PermissionAccessLevel.PermissionsManagement }
    };

    [Theory]
    [MemberData(nameof(KeysAndLevels))]
    public void Catalogue_HasTheKeyWithItsAccessLevel(string key, PermissionAccessLevel level)
        => All.Should().ContainSingle(d => d.Key == key).Which.AccessLevel.Should().Be(level);

    [Fact]
    public void KeysAndLevels_CoverEveryDefinition()
        => KeysAndLevels.Select(row => (string)row[0]).Should().BeEquivalentTo(All.Select(d => d.Key));

    [Fact]
    public void EveryCreateUpdateDeleteAndRevoke_RequiresItsResourcesRead()
    {
        var reads = All.Where(d => d.Operation == "read").ToDictionary(d => (d.Module, d.Resource), d => d.Key);

        // role-policies has no read of its own: attaching needs roles.read and policies.read (asserted below)
        foreach (var definition in All.Where(d => d.Operation is "create" or "update" or "delete" or "revoke" && d.Resource != "role-policies"))
        {
            reads.Should().ContainKey((definition.Module, definition.Resource), $"{definition.Key} needs a read key for its resource");
            definition.Requires.Should().Contain(reads[(definition.Module, definition.Resource)], $"{definition.Key} is not much use without reading the resource");
        }
    }

    [Theory]
    [InlineData("auth.roles.assign", new[] { "auth.members.read", "auth.roles.read" })]
    [InlineData("auth.role-policies.create", new[] { "auth.roles.read", "auth.policies.read" })]
    [InlineData("auth.role-policies.delete", new[] { "auth.roles.read", "auth.policies.read" })]
    [InlineData("auth.policies.create", new[] { "auth.policies.read", "auth.permissions.read" })]
    [InlineData("auth.policies.update", new[] { "auth.policies.read", "auth.permissions.read" })]
    [InlineData("auth.policies.delete", new[] { "auth.policies.read", "auth.permissions.read" })]
    [InlineData("settings.update", new[] { "settings.read" })]
    [InlineData("settings.below.delete", new[] { "settings.below.read" })]
    [InlineData("events.retry", new[] { "events.read" })]
    public void Requires_AcrossResourcesAndSettings_AsDesigned(string key, string[] requires)
        => All.Single(d => d.Key == key).Requires.Should().BeEquivalentTo(requires);

    [Fact]
    public void ReadsAndDelegate_RequireNothing()
        => All.Where(d => d.Operation == "read" || d.Key == "auth.scopes.delegate").Should().OnlyContain(d => d.Requires.Count == 0);

    [Fact]
    public void Names_AreUniqueSoTwoPermissionsNeverLookTheSame()
        => All.Select(d => d.Name).Should().OnlyHaveUniqueItems();

    [Fact]
    public void NoDefinition_IsSystemOnly()
        => All.Should().OnlyContain(d => !d.SystemOnly);

    [Fact]
    public void Texts_NameNoApplicationConcept()
    {
        // The framework knows no application concepts: a project or a workspace belongs to an app
        var applicationWord = new System.Text.RegularExpressions.Regex(@"\b(project|workspace)s?\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        foreach (var definition in All)
        {
            var text = $"{definition.Name} {definition.Description} {definition.TranslatorNote}";
            applicationWord.IsMatch(text).Should().BeFalse($"{definition.Key} must stay framework-neutral");
        }
    }

    [Fact]
    public void Descriptions_NameTheOtherPermissionsTheyMention()
    {
        // "(Update Policies)" and "Usually held with Read Roles": each capitalized pair must be a real permission name
        var names = All.Select(d => d.Name).ToHashSet(StringComparer.Ordinal);
        var verbs = new[] { "Read", "Create", "Update", "Delete", "Remove", "Send", "Resend", "Revoke", "Regenerate", "Clear", "Attach", "Detach", "Assign", "Delegate" };

        // The finder must really find them, or this test would pass on nothing
        All.SelectMany(d => MentionedNames(d.Description, verbs)).Count().Should().BeGreaterThan(40);

        foreach (var definition in All)
        {
            foreach (var mentioned in MentionedNames(definition.Description, verbs))
            {
                // A mention may stop before "to" or "from" ("Attach Policies" for "Attach Policies to Roles")
                names.Any(n => n.StartsWith(mentioned, StringComparison.Ordinal)).Should().BeTrue($"{definition.Key}'s description mentions '{mentioned}', which is not a permission name");
            }
        }
    }

    [Fact]
    public void SystemOnlyDefinition_IsAllowedByTheConvention()
    {
        // No framework key is System-only after GU-118 D12; the flag has no convention rule of its own
        var definition = PermissionDefinitions.Valid("auth.tenants.create", PermissionAccessLevel.Write) with { SystemOnly = true };

        PermissionConvention.Validate(definition).Should().BeEmpty();
    }


    /// <summary>Phrases like "Update Policies" or "Read Roles" inside a description: a verb and the capitalized words after it.</summary>
    private static IEnumerable<string> MentionedNames(string text, string[] verbs)
    {
        // A name ends where a word ends with punctuation: "Assign Roles." or "(Update Policies)"
        var tokens = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var clean = tokens.Select(t => t.Trim('(', ')', ',', '.', ';', ':')).ToArray();
        static bool EndsName(string token) => token.EndsWith('.') || token.EndsWith(',') || token.EndsWith(')') || token.EndsWith(';') || token.EndsWith(':');

        for (var i = 0; i < tokens.Length; i++)
        {
            if (!verbs.Contains(clean[i], StringComparer.Ordinal) || EndsName(tokens[i]) || i + 1 >= tokens.Length || !char.IsUpper(clean[i + 1][0]))
            {
                continue;
            }

            // Names are Verb Noun [Noun...]; a sentence like "Does not allow reading..." never starts one
            var parts = new List<string> { clean[i] };
            for (var j = i + 1; j < tokens.Length && char.IsUpper(clean[j][0]); j++)
            {
                parts.Add(clean[j]);
                if (EndsName(tokens[j]))
                {
                    break;
                }
            }

            yield return string.Join(' ', parts);
        }
    }
}
