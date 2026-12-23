// The performance test of GU-40 (object-level security), task 1. Run by hand, not in the test suites:
//   dotnet run -c Release --project perf/GroundUp.Security.Performance            (10 million records)
//   dotnet run -c Release --project perf/GroundUp.Security.Performance -- --quick (1 million, to try it out)
// Options: --records N, --runs N, --connection "<connection string>" (use an existing empty database instead of Docker).
using System.Diagnostics;
using GroundUp.Security.Performance;
using GroundUp.Security.Performance.Model;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Testcontainers.PostgreSql;

var quick = args.Contains("--quick");
var records = Option("--records") ?? (quick ? 1_000_000 : 10_000_000);
var runs = Option("--runs") ?? 5;
var connection = OptionText("--connection");
var sizes = new Sizes(
    BigRecords: records,
    BigContainers: 5_000,
    CrossScopes: 200,
    CrossRecordsPerScope: quick ? 1_000 : 5_000,
    SingleRecords: quick ? 200_000 : 1_000_000,
    SingleGrants: quick ? 20_000 : 100_000,
    TreeSizes: quick ? [5_000] : [5_000, 50_000]);

var clock = Stopwatch.StartNew();
void Log(string message) => Console.WriteLine($"[{clock.Elapsed:hh\\:mm\\:ss}] {message}");

PostgreSqlContainer? container = null;
if (connection is null)
{
    Log("Starting Postgres (postgres:16-alpine)");
    container = new PostgreSqlBuilder()
        .WithImage("postgres:16-alpine")
        .WithCommand("-c", "shared_buffers=1GB", "-c", "work_mem=64MB", "-c", "max_wal_size=8GB", "-c", "effective_cache_size=3GB")
        .WithCreateParameterModifier(p => p.HostConfig.ShmSize = 1L << 30)
        .Build();
    await container.StartAsync();
    connection = container.GetConnectionString();
}

try
{
    await using var dataSource = NpgsqlDataSource.Create(connection);
    var options = new DbContextOptionsBuilder<PerfDbContext>().UseNpgsql(dataSource).Options;

    Log($"Building the data: {sizes.BigRecords:N0} records in the big scope");
    var build = Stopwatch.StartNew();
    var dataset = await new DataBuilder(dataSource, options, Log).BuildAsync(sizes);
    build.Stop();

    var environment = new Dictionary<string, string>();
    await using (var command = dataSource.CreateCommand(
        "SELECT version(), current_setting('shared_buffers'), current_setting('work_mem'), " +
        "pg_size_pretty(pg_total_relation_size('\"Records\"')), pg_size_pretty(pg_total_relation_size('\"EffectiveGrants\"'))"))
    await using (var reader = await command.ExecuteReaderAsync())
    {
        await reader.ReadAsync();
        environment["Postgres"] = reader.GetString(0).Split(',')[0];
        environment["Settings"] = $"shared_buffers {reader.GetString(1)}, work_mem {reader.GetString(2)}";
        environment["Table sizes"] = $"Records {reader.GetString(3)} with indexes, EffectiveGrants {reader.GetString(4)}";
    }

    var runner = new Runner(options, runs, Log);
    Log("Reads");
    await Measurements.RunAsync(runner, dataset);
    Log("Recompute");
    await RecomputeMeasurements.RunAsync(runner, dataset);

    var path = Report.Write(Path.Combine(RepositoryRoot(), "perf", "results"), dataset, runner, environment, build.Elapsed);
    Log($"Results: {path}");
}
finally
{
    if (container is not null)
        await container.DisposeAsync();
}

int? Option(string name) => OptionText(name) is string v ? int.Parse(v) : null;

string? OptionText(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static string RepositoryRoot()
{
    for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        if (File.Exists(Path.Combine(dir.FullName, "groundup.sln")))
            return dir.FullName;
    return Directory.GetCurrentDirectory();
}
