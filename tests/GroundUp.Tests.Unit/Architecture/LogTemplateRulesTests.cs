using System.Text.RegularExpressions;

namespace GroundUp.Tests.Unit.Architecture;

/// <summary>
/// No personal data or secrets in log lines (GU-123, R3.1): no log call in <c>src/</c> or <c>apps/</c> names an email
/// address, a person's name, a password, a secret, a token, an authorization code or an invitation link in its template.
/// Log ids instead. The allow-list holds the development-only exceptions, each with its reason; an entry that no longer
/// matches anything fails too, so the list cannot go stale.
/// </summary>
public sealed partial class LogTemplateRulesTests
{
    /// <summary>(file relative to the repo root, placeholder) → why it is allowed.</summary>
    private static readonly Dictionary<(string File, string Placeholder), string> Allowed = new()
    {
        [("src/GroundUp.Auth.Services/Invitations/LoggingInvitationEmailSender.cs", "AcceptUrl")] =
            "The fallback sender logs the accept link in Development only, so a developer can follow it.",
        [("apps/ProjectTracker/ProjectTracker.Api/Dev/DevMailboxInvitationEmailSender.cs", "AcceptUrl")] =
            "The sample's development mailbox, registered in Development only.",
        [("apps/ProjectTracker/ProjectTracker.Api/Dev/DevSettingsSeeder.cs", "AcceptUrl")] =
            "The accept URL pattern with a {token} placeholder, not a link anyone can use.",
    };

    /// <summary>Placeholder names that would put personal data or a secret in a log line (whole names, any case).</summary>
    [GeneratedRegex(@"^(\w*Email|Recipient|\w*DisplayName|\w*Password|\w*Secret|Token|AccessToken|RefreshToken|IdToken|BearerToken|Code|AuthorizationCode|AuthCode|AcceptUrl|JoinUrl|InviteUrl)$", RegexOptions.IgnoreCase)]
    private static partial Regex ForbiddenName();

    /// <summary>A log call from <c>.LogX(</c> to its closing <c>);</c>, templates on the next line included.</summary>
    [GeneratedRegex(@"\.Log(Trace|Debug|Information|Warning|Error|Critical)\((?<call>.*?)\);", RegexOptions.Singleline)]
    private static partial Regex LogCall();

    /// <summary>A message template placeholder, <c>{Name}</c>, <c>{Name:format}</c> or <c>{@Name}</c>.</summary>
    [GeneratedRegex(@"\{[@$]?(?<name>[A-Za-z_]\w*)(?:[,:][^}]*)?\}")]
    private static partial Regex Placeholder();

    [Fact]
    public void LogTemplates_NameNoPersonalDataOrSecrets()
    {
        var root = RepoRoot();
        var found = new List<(string File, string Placeholder, int Line)>();
        foreach (var path in SourceFiles(root))
        {
            var text = File.ReadAllText(path);
            var relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            foreach (Match call in LogCall().Matches(text))
            {
                foreach (var name in ForbiddenPlaceholders(call.Groups["call"].Value))
                {
                    found.Add((relative, name, text[..call.Index].Count(c => c == '\n') + 1));
                }
            }
        }

        var violations = found.Where(f => !Allowed.ContainsKey((f.File, f.Placeholder))).ToList();
        Assert.True(violations.Count == 0,
            "Log templates that name personal data or a secret (log an id instead):\n"
            + string.Join("\n", violations.Select(v => $"  {v.File}:{v.Line} {{{v.Placeholder}}}")));

        var stale = Allowed.Keys.Where(a => !found.Any(f => f.File == a.File && f.Placeholder == a.Placeholder)).ToList();
        Assert.True(stale.Count == 0,
            "Allow-list entries that match nothing any more (remove them):\n" + string.Join("\n", stale.Select(s => $"  {s.File} {{{s.Placeholder}}}")));
    }

    [Theory]
    [InlineData("\"Created {UserId} in {TenantId}\", id, tenant", new string[0])]
    [InlineData("\"Token expires in {TokenMinutes}\", minutes", new string[0])]
    [InlineData("\"For {Email}\", email", new[] { "Email" })]
    [InlineData("\"For {userEmail} and {@DisplayName}\", a, b", new[] { "userEmail", "DisplayName" })]
    [InlineData("\n    \"Code {Code:l} with {AccessToken}\",\n    code, token", new[] { "Code", "AccessToken" })]
    public void ForbiddenPlaceholders_FindsWholeNamesOnly(string call, string[] expected)
        => Assert.Equal(expected, ForbiddenPlaceholders(call));

    private static IEnumerable<string> ForbiddenPlaceholders(string call)
        => Placeholder().Matches(call).Select(m => m.Groups["name"].Value).Where(name => ForbiddenName().IsMatch(name)).Distinct();

    private static IEnumerable<string> SourceFiles(string root)
        => new[] { "src", "apps" }
            .Select(folder => Path.Combine(root, folder))
            .Where(Directory.Exists)
            .SelectMany(folder => Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories))
            .Where(path =>
            {
                var parts = path.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                return !parts.Any(p => p is "bin" or "obj" or "node_modules") && !parts.Any(p => p.Contains("Tests", StringComparison.Ordinal));
            });

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "groundup.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("groundup.sln not found above the test output folder.");
    }
}
