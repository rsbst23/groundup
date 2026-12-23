using GroundUp.Security.Performance.Model;
using Npgsql;
using NpgsqlTypes;

namespace GroundUp.Security.Performance;

/// <summary>Postgres binary COPY for loading the prototype tables (and for the COPY way of writing a recompute).</summary>
public static class BulkCopy
{
    public static async Task ContainersAsync(NpgsqlConnection connection, IEnumerable<PerfContainer> rows)
    {
        await using var writer = await connection.BeginBinaryImportAsync(
            "COPY \"Containers\" (\"Id\", \"ScopeId\", \"ParentId\") FROM STDIN (FORMAT BINARY)");
        foreach (var r in rows)
        {
            await writer.StartRowAsync();
            await writer.WriteAsync(r.Id, NpgsqlDbType.Uuid);
            await writer.WriteAsync(r.ScopeId, NpgsqlDbType.Uuid);
            if (r.ParentId is Guid parent)
                await writer.WriteAsync(parent, NpgsqlDbType.Uuid);
            else
                await writer.WriteNullAsync();
        }
        await writer.CompleteAsync();
    }

    public static async Task GrantsAsync(NpgsqlConnection connection, IEnumerable<PerfGrant> rows)
    {
        await using var writer = await connection.BeginBinaryImportAsync(
            "COPY \"AccessGrants\" (\"Id\", \"ScopeId\", \"ItemId\", \"RoleId\", \"PolicyId\") FROM STDIN (FORMAT BINARY)");
        foreach (var r in rows)
        {
            await writer.StartRowAsync();
            await writer.WriteAsync(r.Id, NpgsqlDbType.Uuid);
            await writer.WriteAsync(r.ScopeId, NpgsqlDbType.Uuid);
            await writer.WriteAsync(r.ItemId, NpgsqlDbType.Uuid);
            await writer.WriteAsync(r.RoleId, NpgsqlDbType.Uuid);
            await writer.WriteAsync(r.PolicyId, NpgsqlDbType.Uuid);
        }
        await writer.CompleteAsync();
    }

    public static async Task EffectiveGrantsAsync(NpgsqlConnection connection, IEnumerable<PerfEffectiveGrant> rows)
    {
        await using var writer = await connection.BeginBinaryImportAsync(
            "COPY \"EffectiveGrants\" (\"ItemId\", \"PairKey\", \"PolicyId\", \"SourceItemId\", \"ScopeId\", \"RoleId\") FROM STDIN (FORMAT BINARY)");
        foreach (var r in rows)
        {
            await writer.StartRowAsync();
            await writer.WriteAsync(r.ItemId, NpgsqlDbType.Uuid);
            await writer.WriteAsync(r.PairKey, NpgsqlDbType.Uuid);
            await writer.WriteAsync(r.PolicyId, NpgsqlDbType.Uuid);
            await writer.WriteAsync(r.SourceItemId, NpgsqlDbType.Uuid);
            await writer.WriteAsync(r.ScopeId, NpgsqlDbType.Uuid);
            await writer.WriteAsync(r.RoleId, NpgsqlDbType.Uuid);
        }
        await writer.CompleteAsync();
    }
}
