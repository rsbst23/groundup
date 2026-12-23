using System.Linq.Expressions;
using System.Reflection;
using GroundUp.Core.Entities;
using GroundUp.Security.Core.Configuration;
using GroundUp.Security.Core.Entities;
using GroundUp.Security.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;
using NpgsqlTypes;

namespace GroundUp.Security.Data.Postgres;

/// <summary>
/// Rewrites effective grants on a context (GU-40, design E4, G3, P5): takes the scope's advisory lock, reads the
/// container tree from the app's table and the scope's grants, computes in C#, deletes the old rows of the items and
/// writes the new ones with COPY. In the context's transaction when there is one, else in its own.
/// </summary>
internal static class AccessRecomputer
{
    private static readonly MethodInfo LoadTreeMethod = typeof(AccessRecomputer)
        .GetMethod(nameof(LoadTreeCoreAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    /// <summary>Recomputes <paramref name="itemIds"/> of <paramref name="itemType"/> in <paramref name="scopeId"/>.</summary>
    public static async Task RecomputeAsync(
        DbContext db, SecurityOptions options, Guid scopeId, string itemType, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        if (itemIds.Count == 0)
        {
            return;
        }

        var owned = db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;
        try
        {
            await LockAsync(db, scopeId, cancellationToken);
            List<EffectiveGrant> rows;
            Guid[] items;
            if (options.Container(itemType) is { } container)
            {
                var tree = await LoadTreeAsync(db, container, scopeId, cancellationToken);
                var grants = await db.Set<AccessGrant>().AsNoTracking()
                    .Where(g => g.ScopeId == scopeId && g.ItemType == itemType)
                    .ToListAsync(cancellationToken);
                items = EffectiveGrantCalculator.SubtreeIds(tree, itemIds).ToArray();
                rows = EffectiveGrantCalculator.ForSubtrees(tree, grants, itemIds);
            }
            else if (options.SecuredTypes.Any(s => s.ItemType == itemType && s.UsesRecordGrants))
            {
                items = itemIds.Distinct().ToArray();
                var ids = items;
                var grants = await db.Set<AccessGrant>().AsNoTracking()
                    .Where(g => g.ItemType == itemType && ids.Contains(g.ItemId))
                    .ToListAsync(cancellationToken);
                rows = EffectiveGrantCalculator.ForRecords(grants);
            }
            else
            {
                throw new InvalidOperationException($"{itemType} is neither a container type nor a secured type with record grants.");
            }

            await db.Set<EffectiveGrant>().Where(e => items.Contains(e.ItemId)).ExecuteDeleteAsync(cancellationToken);
            await CopyAsync(db, rows, cancellationToken);
            if (owned is not null)
            {
                await owned.CommitAsync(cancellationToken);
            }
        }
        finally
        {
            if (owned is not null)
            {
                await owned.DisposeAsync();
            }
        }
    }

    /// <summary>Removes the grants and effective rows of deleted items (a container, or a record with record grants).</summary>
    public static async Task RemoveItemsAsync(DbContext db, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken)
    {
        if (itemIds.Count == 0)
        {
            return;
        }

        var ids = itemIds.Distinct().ToArray();
        await db.Set<AccessGrant>().Where(g => ids.Contains(g.ItemId)).ExecuteDeleteAsync(cancellationToken);
        await db.Set<EffectiveGrant>().Where(e => ids.Contains(e.ItemId)).ExecuteDeleteAsync(cancellationToken);
    }

    /// <summary>The parent and scope of a container as stored, or null when it does not exist.</summary>
    public static async Task<(Guid? ParentId, Guid ScopeId)?> FindStoredAsync(DbContext db, ContainerType container, Guid id, CancellationToken cancellationToken)
    {
        var tree = await (Task<List<ContainerNodeInScope>>)LoadTreeMethod.MakeGenericMethod(container.ClrType)
            .Invoke(null, [db, container, null, id, cancellationToken])!;
        return tree.Count == 0 ? null : (tree[0].ParentId, tree[0].ScopeId);
    }

    /// <summary>Serializes recomputes of one scope until the transaction ends (G3).</summary>
    private static Task LockAsync(DbContext db, Guid scopeId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock({0})", [BitConverter.ToInt64(scopeId.ToByteArray(), 0)], cancellationToken);

    private static async Task<List<ContainerNode>> LoadTreeAsync(DbContext db, ContainerType container, Guid scopeId, CancellationToken cancellationToken)
    {
        var nodes = await (Task<List<ContainerNodeInScope>>)LoadTreeMethod.MakeGenericMethod(container.ClrType)
            .Invoke(null, [db, container, scopeId, null, cancellationToken])!;
        return nodes.Select(n => new ContainerNode(n.Id, n.ParentId)).ToList();
    }

    /// <summary>The containers of a scope, or the one with <paramref name="id"/>, as stored.</summary>
    private static async Task<List<ContainerNodeInScope>> LoadTreeCoreAsync<TContainer>(
        DbContext db, ContainerType container, Guid? scopeId, Guid? id, CancellationToken cancellationToken)
        where TContainer : BaseEntity
    {
        var typed = (ContainerType<TContainer>)container;
        var c = Expression.Parameter(typeof(TContainer), "container");
        var scopeBody = ExpressionRebinder.Inline(typed.Scope, c);
        var parentBody = ExpressionRebinder.Inline(typed.Parent, c);
        Expression where = scopeId is Guid s
            ? Expression.Equal(scopeBody, Expression.Constant(s))
            : Expression.Equal(Expression.Property(c, nameof(BaseEntity.Id)), Expression.Constant(id!.Value));
        var select = Expression.Lambda<Func<TContainer, ContainerNodeInScope>>(
            Expression.New(
                typeof(ContainerNodeInScope).GetConstructors()[0],
                Expression.Property(c, nameof(BaseEntity.Id)),
                parentBody,
                scopeBody),
            c);
        return await db.Set<TContainer>().AsNoTracking()
            .Where(Expression.Lambda<Func<TContainer, bool>>(where, c))
            .Select(select)
            .ToListAsync(cancellationToken);
    }


    private static async Task CopyAsync(DbContext db, IReadOnlyCollection<EffectiveGrant> rows, CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
        {
            return;
        }

        var entity = db.Model.FindEntityType(typeof(EffectiveGrant))
            ?? throw new InvalidOperationException("The context has no EffectiveGrant: apply SecurityModel in OnModelCreating.");
        var table = StoreObjectIdentifier.Table(entity.GetTableName()!, entity.GetSchema());
        string Column(string property) => Quote(entity.FindProperty(property)!.GetColumnName(table)!);
        var copy = $"COPY {(entity.GetSchema() is { } schema ? Quote(schema) + "." : "")}{Quote(entity.GetTableName()!)} " +
            $"({Column(nameof(EffectiveGrant.ItemId))}, {Column(nameof(EffectiveGrant.PairKey))}, {Column(nameof(EffectiveGrant.PolicyId))}, " +
            $"{Column(nameof(EffectiveGrant.SourceItemId))}, {Column(nameof(EffectiveGrant.ScopeId))}, {Column(nameof(EffectiveGrant.RoleId))}) " +
            "FROM STDIN (FORMAT BINARY)";

        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await using var writer = await connection.BeginBinaryImportAsync(copy, cancellationToken);
        foreach (var row in rows)
        {
            await writer.StartRowAsync(cancellationToken);
            await writer.WriteAsync(row.ItemId, NpgsqlDbType.Uuid, cancellationToken);
            await writer.WriteAsync(row.PairKey, NpgsqlDbType.Uuid, cancellationToken);
            await writer.WriteAsync(row.PolicyId, NpgsqlDbType.Uuid, cancellationToken);
            await writer.WriteAsync(row.SourceItemId, NpgsqlDbType.Uuid, cancellationToken);
            await writer.WriteAsync(row.ScopeId, NpgsqlDbType.Uuid, cancellationToken);
            await writer.WriteAsync(row.RoleId, NpgsqlDbType.Uuid, cancellationToken);
        }

        await writer.CompleteAsync(cancellationToken);
    }

    private static string Quote(string identifier) => "\"" + identifier.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";

    /// <summary>A container as read for a recompute or a move check.</summary>
    private sealed record ContainerNodeInScope(Guid Id, Guid? ParentId, Guid ScopeId);
}
