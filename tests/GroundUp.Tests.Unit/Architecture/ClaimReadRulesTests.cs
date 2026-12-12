using System.Text.RegularExpressions;

namespace GroundUp.Tests.Unit.Architecture;

/// <summary>
/// GU-112 (design §3): the request's scope and tenant come from one place, the scope resolution
/// middleware. Code that reads the token's <c>tid</c> or <c>scp</c> claim itself would ignore the scope
/// a browser tab named and act in the token's default instead. This test scans <c>src/**/*.cs</c> for
/// such reads and fails outside the allowlist. Code that needs the current tenant or scope uses
/// <c>ITenantContext</c> or <c>ICurrentScope</c>.
/// </summary>
public sealed class ClaimReadRulesTests
{
    /// <summary>The files that may read the claims, by name, each with the reason.</summary>
    private static readonly IReadOnlyDictionary<string, string> Allowlist = new Dictionary<string, string>
    {
        ["RequestScopeResolutionMiddleware.cs"] = "the one resolution point: the token's tid is the default tenant",
        ["JwtCurrentScope.cs"] = "the token's scp is the default scope when the request names none",
        ["JwtAuthenticationMiddleware.cs"] = "the token's own revocation check, for the organization it was issued in",
        ["TokenRefreshMiddleware.cs"] = "a refreshed token keeps the old token's tid and scp",
        ["AuthController.cs"] = "refresh, set-scope and /auth/me's default work on the token itself",
    };

    // FindFirst/FindAll/FindFirstValue/HasClaim with the claim, or a claim Type compared with it
    private static readonly Regex ClaimRead = new(
        @"(\b(FindFirst|FindAll|FindFirstValue|HasClaim)\s*\(\s*[^)]*|\.Type\s*==\s*[^;)&|]*)(TenantIdClaimType\b|ScopeClaim\.Type\b|""tid""|""scp"")",
        RegexOptions.Compiled);

    [Fact]
    public void SourceFiles_OutsideAllowlist_DoNotReadTenantOrScopeClaims()
    {
        var violations = FindReaders()
            .Where(r => !Allowlist.ContainsKey(Path.GetFileName(r.File)))
            .Select(r => $"{r.File}:{r.Line}: {r.Text}")
            .ToList();

        Assert.True(violations.Count == 0,
            "Read the tenant and scope through ITenantContext and ICurrentScope, not the token's claims (GU-112):"
            + Environment.NewLine + string.Join(Environment.NewLine, violations));
    }

    [Fact]
    public void Allowlist_EveryEntry_StillReadsTheClaims()
    {
        var readers = FindReaders().Select(r => Path.GetFileName(r.File)).ToHashSet();

        var stale = Allowlist.Keys.Where(file => !readers.Contains(file)).ToList();

        Assert.True(stale.Count == 0, "Remove allowlist entries that no longer read the claims: " + string.Join(", ", stale));
    }

    private static IEnumerable<(string File, int Line, string Text)> FindReaders()
    {
        var root = FindRepositoryRoot();
        var src = Path.Combine(root, "src");
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.Ordinal) || relative.Contains("/bin/", StringComparison.Ordinal))
            {
                continue;
            }

            var lines = File.ReadAllLines(file);
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (line.StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                if (ClaimRead.IsMatch(line))
                {
                    yield return (relative, i + 1, line);
                }
            }
        }
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "groundup.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("groundup.sln not found above " + AppContext.BaseDirectory);
    }
}