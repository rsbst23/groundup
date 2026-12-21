using System.Text.RegularExpressions;

namespace GroundUp.Tests.Unit.Architecture;

/// <summary>
/// GU-84: <c>docs/auth-flows.md</c> names, for every flow, the tests that prove it. These tests keep those
/// names true: a renamed or deleted test, e2e title or TESTING.md part fails the build until the document
/// follows, and so does a link to a heading of the document that no longer exists.
/// <para>Reference formats (design §2), on a <c>**Proved by:**</c> line:</para>
/// <list type="bullet">
/// <item>a .NET test: <c>`Class.Method`</c>, where <c>Class.cs</c> is a file under <c>tests/</c> or <c>apps/</c>;</item>
/// <item>an e2e test: <c>e2e `file.spec.ts` "title"</c>, the test's full title;</item>
/// <item>a manual part: <c>TESTING.md 5.4</c> or <c>TESTING.md Part 4</c>, in the web app's guide; several as
/// <c>TESTING.md 5.3, 5.4 and 5.5</c>.</item>
/// </list>
/// A flow with no test says why on a line starting <c>No test:</c>.
/// </summary>
public sealed class AuthFlowsDocTests
{
    private const string DocumentPath = "docs/auth-flows.md";
    private const string TestingGuidePath = "apps/ProjectTracker/ProjectTracker.Web/TESTING.md";
    private const string E2eFolder = "apps/ProjectTracker/ProjectTracker.Web/e2e";

    /// <summary>The <c>##</c> sections whose <c>###</c> headings are flows.</summary>
    private static readonly string[] FlowSections = ["Standard Organizations", "Enterprise Organizations", "During a Session"];

    /// <summary>The documents that may link headings of <c>docs/auth-flows.md</c>.</summary>
    private static readonly string[] LinkingDocuments = ["ARCHITECTURE.md", "docs/enterprise-admin-guide.md"];

    private static readonly Regex DotNetReference = new(@"`([A-Z]\w*)\.([A-Z]\w*)`", RegexOptions.Compiled);
    private static readonly Regex E2eReference = new(@"e2e `([\w.-]+\.spec\.ts)` ""([^""]+)""", RegexOptions.Compiled);
    private static readonly Regex TestingReference = new(
        @"TESTING\.md ((?:(?:Part \d+[A-Z]?|\d+[A-Z]?\.\d+)(?:, | and |, and )?)+)", RegexOptions.Compiled);
    private static readonly Regex TestingItem = new(@"Part (\d+[A-Z]?)|(\d+[A-Z]?\.\d+)", RegexOptions.Compiled);
    private static readonly Regex DocumentLink = new(@"auth-flows\.md#([\w-]+)", RegexOptions.Compiled);

    private static readonly Lazy<string> Root = new(FindRepositoryRoot);
    private static readonly Lazy<string[]> DocumentLines = new(() => File.ReadAllLines(Path.Combine(Root.Value, DocumentPath)));

    [Fact]
    public void EveryFlow_NamesItsProof()
    {
        var missing = Flows()
            .Where(f => !f.Lines.Any(l => l.StartsWith("**Proved by:**", StringComparison.Ordinal)
                                          || l.StartsWith("No test:", StringComparison.Ordinal)))
            .Select(f => f.Heading)
            .ToList();

        Assert.True(missing.Count == 0,
            $"Each flow in {DocumentPath} needs a **Proved by:** line, or a No test: line saying why: "
            + string.Join(", ", missing));
    }

    [Fact]
    public void DotNetReferences_Exist()
    {
        var files = Directory.EnumerateFiles(Path.Combine(Root.Value, "tests"), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(Root.Value, "apps"), "*.cs", SearchOption.AllDirectories))
            .Where(f => !IsBuildOutput(f))
            .ToLookup(f => Path.GetFileNameWithoutExtension(f), StringComparer.Ordinal);

        var references = ProofLines()
            .SelectMany(p => DotNetReference.Matches(p.Line).Select(m => (p.Section, Class: m.Groups[1].Value, Method: m.Groups[2].Value)))
            .ToList();
        var broken = references
            .Where(r => !files[r.Class].Any(f => DeclaresTest(File.ReadAllText(f), r.Method)))
            .Select(r => $"{r.Section}: {r.Class}.{r.Method}")
            .ToList();

        Assert.True(references.Count > 0, $"No .NET test references found in {DocumentPath}; is the format still `Class.Method`?");
        Assert.True(broken.Count == 0,
            $"{DocumentPath} names tests that do not exist (a file Class.cs with a test method Method):"
            + Environment.NewLine + string.Join(Environment.NewLine, broken));
    }

    [Fact]
    public void E2eReferences_Exist()
    {
        var broken = new List<string>();
        foreach (var (section, line) in ProofLines())
        {
            foreach (Match match in E2eReference.Matches(line))
            {
                var file = Path.Combine(Root.Value, E2eFolder, match.Groups[1].Value);
                var title = match.Groups[2].Value;
                var text = File.Exists(file) ? File.ReadAllText(file).Replace("\\'", "'", StringComparison.Ordinal) : string.Empty;
                if (!new[] { $"'{title}'", $"\"{title}\"", $"`{title}`" }.Any(q => text.Contains(q, StringComparison.Ordinal)))
                {
                    broken.Add($"{section}: {match.Groups[1].Value} \"{title}\"");
                }
            }
        }

        Assert.True(broken.Count == 0,
            $"{DocumentPath} names e2e tests that do not exist in {E2eFolder}:"
            + Environment.NewLine + string.Join(Environment.NewLine, broken));
    }

    [Fact]
    public void TestingReferences_Exist()
    {
        var guide = File.ReadAllLines(Path.Combine(Root.Value, TestingGuidePath));
        var broken = new List<string>();
        foreach (var (section, line) in ProofLines())
        {
            foreach (Match reference in TestingReference.Matches(line))
            {
                foreach (Match item in TestingItem.Matches(reference.Groups[1].Value))
                {
                    var heading = item.Groups[1].Success ? $"## Part {item.Groups[1].Value}:" : $"### {item.Groups[2].Value} ";
                    if (!guide.Any(l => l.StartsWith(heading, StringComparison.Ordinal)))
                    {
                        broken.Add($"{section}: TESTING.md {item.Value}");
                    }
                }
            }
        }

        Assert.True(broken.Count == 0,
            $"{DocumentPath} names parts of {TestingGuidePath} that do not exist:"
            + Environment.NewLine + string.Join(Environment.NewLine, broken));
    }

    [Fact]
    public void Links_PointAtHeadings()
    {
        var anchors = DocumentLines.Value
            .Where(l => l.StartsWith('#'))
            .Select(l => Anchor(l.TrimStart('#').Trim()))
            .ToHashSet(StringComparer.Ordinal);

        var broken = LinkingDocuments
            .Append(DocumentPath)
            .SelectMany(doc => DocumentLink.Matches(File.ReadAllText(Path.Combine(Root.Value, doc)))
                .Select(m => (Doc: doc, Anchor: m.Groups[1].Value)))
            .Concat(DocumentLines.Value.SelectMany(l => Regex.Matches(l, @"\]\(#([\w-]+)\)").Select(m => (Doc: DocumentPath, Anchor: m.Groups[1].Value))))
            .Where(link => !anchors.Contains(link.Anchor))
            .Select(link => $"{link.Doc}: #{link.Anchor}")
            .Distinct()
            .ToList();

        Assert.True(broken.Count == 0,
            $"Links to headings of {DocumentPath} that do not exist:" + Environment.NewLine + string.Join(Environment.NewLine, broken));
    }

    /// <summary>GitHub's anchor for a heading: lower case, punctuation other than <c>-</c> and <c>_</c> dropped, spaces to <c>-</c>.</summary>
    private static string Anchor(string heading) =>
        Regex.Replace(heading.ToLowerInvariant(), @"[^\w\- ]", string.Empty).Replace(' ', '-');

    /// <summary>The flows: each <c>###</c> heading under a flow section, with its lines.</summary>
    private static List<(string Heading, List<string> Lines)> Flows()
    {
        var flows = new List<(string Heading, List<string> Lines)>();
        var inFlowSection = false;
        foreach (var line in DocumentLines.Value)
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                inFlowSection = FlowSections.Contains(line[3..].Trim(), StringComparer.OrdinalIgnoreCase);
            }
            else if (line.StartsWith("### ", StringComparison.Ordinal) && inFlowSection)
            {
                flows.Add((line[4..].Trim(), new List<string>()));
            }
            else if (inFlowSection && flows.Count > 0 && !line.StartsWith("#", StringComparison.Ordinal))
            {
                flows[^1].Lines.Add(line);
            }
        }

        return flows;
    }

    /// <summary>Every <c>**Proved by:**</c> line, with the heading it is under.</summary>
    private static IEnumerable<(string Section, string Line)> ProofLines()
    {
        var section = string.Empty;
        foreach (var line in DocumentLines.Value)
        {
            if (line.StartsWith('#'))
            {
                section = line.TrimStart('#').Trim();
            }
            else if (line.StartsWith("**Proved by:**", StringComparison.Ordinal))
            {
                yield return (section, line);
            }
        }
    }

    private static bool DeclaresTest(string source, string method) =>
        Regex.IsMatch(source, @"\b(?:Task|void)\s+" + Regex.Escape(method) + @"\s*\(");

    private static bool IsBuildOutput(string file)
    {
        var relative = Path.GetRelativePath(Root.Value, file).Replace('\\', '/');
        return relative.Contains("/bin/", StringComparison.Ordinal)
               || relative.Contains("/obj/", StringComparison.Ordinal)
               || relative.Contains("/node_modules/", StringComparison.Ordinal);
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
