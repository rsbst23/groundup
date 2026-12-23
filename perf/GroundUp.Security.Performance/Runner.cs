using System.Diagnostics;
using GroundUp.Security.Performance.Model;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Security.Performance;

/// <summary>One timing: the median and slowest of the measured runs, after one warm-up run.</summary>
public sealed record Result(string Group, string Name, double MedianMs, double MaxMs, long Value, double? TargetMs)
{
    public string Verdict => TargetMs is double t ? (MedianMs <= t ? "yes" : "**no**") : "";
}

/// <summary>Runs each measurement on a fresh context (as a request would), and keeps the query plans asked for.</summary>
public sealed class Runner(DbContextOptions<PerfDbContext> options, int runs, Action<string> log)
{
    public DbContextOptions<PerfDbContext> Options => options;
    public List<Result> Results { get; } = [];
    public List<(string Name, string Plan)> Plans { get; } = [];

    public async Task MeasureAsync(string group, string name, Func<PerfDbContext, Task<long>> run, double? targetMs = null)
    {
        var value = await RunOnceAsync(run);
        var times = new List<double>(runs);
        for (var i = 0; i < runs; i++)
        {
            var watch = Stopwatch.StartNew();
            value = await RunOnceAsync(run);
            times.Add(watch.Elapsed.TotalMilliseconds);
        }
        times.Sort();
        var result = new Result(group, name, times[times.Count / 2], times[^1], value, targetMs);
        Results.Add(result);
        log($"  {group} | {name}: {result.MedianMs:N1} ms (max {result.MaxMs:N1}), {value:N0}");
    }

    /// <summary>Adds a measured time that was taken elsewhere (the recompute's parts).</summary>
    public void Add(Result result)
    {
        Results.Add(result);
        log($"  {result.Group} | {result.Name}: {result.MedianMs:N1} ms, {result.Value:N0}");
    }

    /// <summary>EXPLAIN (ANALYZE, BUFFERS) of the query's SQL as EF sends it; <paramref name="count"/> wraps it in count(*).</summary>
    public async Task ExplainAsync<T>(string name, Func<PerfDbContext, IQueryable<T>> query, bool count = false)
    {
        await using var db = new PerfDbContext(options);
        await db.Database.OpenConnectionAsync();
        await using var command = query(db).CreateDbCommand();
        command.CommandText = "EXPLAIN (ANALYZE, BUFFERS) " + (count ? $"SELECT count(*) FROM ({command.CommandText}) AS t" : command.CommandText);
        command.CommandTimeout = 0;
        var lines = new List<string>();
        await using (var reader = await command.ExecuteReaderAsync())
            while (await reader.ReadAsync())
                lines.Add(reader.GetString(0));
        // Id arrays are printed in full by EXPLAIN; keep the plan readable
        var plan = System.Text.RegularExpressions.Regex.Replace(string.Join('\n', lines), @"'\{[0-9a-f,\-]{300,}\}'",
            m => $"'{{... {m.Value.Count(c => c == ',') + 1:N0} ids}}'");
        Plans.Add((name, plan));
    }

    private async Task<long> RunOnceAsync(Func<PerfDbContext, Task<long>> run)
    {
        await using var db = new PerfDbContext(options);
        db.Database.SetCommandTimeout(TimeSpan.FromMinutes(10));
        return await run(db);
    }
}
