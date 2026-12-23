using System.Runtime.InteropServices;
using System.Text;

namespace GroundUp.Security.Performance;

/// <summary>Writes the results and the query plans as Markdown, for the design's last section.</summary>
public static class Report
{
    public static string Write(string directory, Dataset d, Runner run, IReadOnlyDictionary<string, string> environment, TimeSpan buildTime)
    {
        Directory.CreateDirectory(directory);
        var name = $"{DateTime.UtcNow:yyyy-MM-dd-HHmm}-{d.Sizes.BigRecords / 1_000_000.0:0.#}M";
        var s = new StringBuilder();
        s.AppendLine($"# Object-level security: performance test ({DateTime.UtcNow:yyyy-MM-dd HH:mm} UTC)");
        s.AppendLine();
        s.AppendLine("## Environment");
        s.AppendLine($"- Machine: {Environment.ProcessorCount} logical processors, {RuntimeInformation.OSDescription}, .NET {Environment.Version}");
        foreach (var (key, value) in environment)
            s.AppendLine($"- {key}: {value}");
        s.AppendLine($"- Big scope: {d.Sizes.BigRecords:N0} records in {d.Sizes.BigContainers:N0} containers (6 levels deep), {d.BigEffectiveRows:N0} effective grant rows");
        s.AppendLine($"- {d.CrossScopes.Length} small scopes of {d.Sizes.CrossRecordsPerScope:N0} records; single-record scope of {d.Sizes.SingleRecords:N0} records with {d.Sizes.SingleGrants:N0} grants");
        s.AppendLine($"- Building the data took {buildTime.TotalMinutes:N1} minutes");
        s.AppendLine("- Each timing: the median of the runs after one warm-up run, on a fresh EF context (as a request); warm cache");
        foreach (var group in run.Results.GroupBy(r => r.Group))
        {
            s.AppendLine();
            s.AppendLine($"## {group.Key}");
            s.AppendLine("| Measurement | Median ms | Slowest ms | Rows or count | Target ms | Met |");
            s.AppendLine("|---|---:|---:|---:|---:|---|");
            foreach (var r in group)
                s.AppendLine($"| {r.Name} | {r.MedianMs:N1} | {r.MaxMs:N1} | {r.Value:N0} | {(r.TargetMs is double t ? t.ToString("N0") : "")} | {r.Verdict} |");
        }
        s.AppendLine();
        s.AppendLine("## Query plans");
        foreach (var (planName, plan) in run.Plans)
        {
            s.AppendLine();
            s.AppendLine($"### {planName}");
            s.AppendLine("```");
            s.AppendLine(plan);
            s.AppendLine("```");
        }
        var path = Path.Combine(directory, name + ".md");
        File.WriteAllText(path, s.ToString().Replace("\r\n", "\n"), new UTF8Encoding(false));
        return path;
    }
}
