using System.Linq.Expressions;
using System.Runtime.CompilerServices;
using GroundUp.Core.Entities;
using GroundUp.Security.Core.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace GroundUp.Security.Data.Postgres;

/// <summary>
/// Keeps effective grants in step with the app's containers on save (GU-40, design E5): a container added (its
/// parent's grants at once, G5), moved (it and everything below it) or deleted (its grants removed), and a deleted
/// record with single-record grants (G2). In the save's transaction, so the change and its grants commit together; a
/// save without one gets one. A move under its own descendant, or to a parent of another scope, is refused before
/// anything is written (G4). The app's service should refuse those first, with a message; this is the last guard.
/// Synchronous saves that touch containers are refused: the recompute is asynchronous.
/// </summary>
public sealed class AccessChangeInterceptor : SaveChangesInterceptor
{
    private readonly SecurityOptions _options;
    private readonly Dictionary<Type, (ContainerType Type, string Parent, string Scope)> _containers;
    private readonly ConditionalWeakTable<DbContext, PendingChanges> _pending = new();

    /// <summary>Initializes a new instance of the <see cref="AccessChangeInterceptor"/> class.</summary>
    public AccessChangeInterceptor(SecurityOptions options)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _containers = options.Containers.ToDictionary(
            c => c.ClrType,
            c => (c, MemberName(c.ParentExpression), MemberName(c.ScopeExpression)));
    }

    /// <inheritdoc />
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context && Changed(context).Any())
        {
            throw new InvalidOperationException("Saving changes to secured containers or records needs SaveChangesAsync.");
        }

        return result;
    }

    /// <inheritdoc />
    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not { } context)
        {
            return result;
        }

        var changes = new PendingChanges();
        var tracked = TrackedNodes(context);
        foreach (var entry in Changed(context))
        {
            if (_containers.TryGetValue(entry.Metadata.ClrType, out var container))
            {
                var id = (Guid)entry.Property(nameof(BaseEntity.Id)).CurrentValue!;
                var scope = (Guid)entry.Property(container.Scope).CurrentValue!;
                switch (entry.State)
                {
                    case EntityState.Added:
                        await CheckParentAsync(context, container.Type, tracked, id, scope, (Guid?)entry.Property(container.Parent).CurrentValue, cancellationToken);
                        changes.Roots.Add((scope, container.Type.ItemType, id));
                        break;
                    case EntityState.Modified when entry.Property(container.Scope).IsModified
                        && !Equals(entry.Property(container.Scope).OriginalValue, entry.Property(container.Scope).CurrentValue):
                        throw new InvalidOperationException($"A {container.Type.Singular()} cannot move to another scope.");
                    case EntityState.Modified when entry.Property(container.Parent).IsModified:
                        await CheckParentAsync(context, container.Type, tracked, id, scope, (Guid?)entry.Property(container.Parent).CurrentValue, cancellationToken);
                        changes.Roots.Add((scope, container.Type.ItemType, id));
                        break;
                    case EntityState.Deleted:
                        changes.Removed.Add(id);
                        break;
                }
            }
            else if (entry.State == EntityState.Deleted && _options.SecuredOf(entry.Metadata.ClrType) is { UsesRecordGrants: true })
            {
                changes.Removed.Add((Guid)entry.Property(nameof(BaseEntity.Id)).CurrentValue!);
            }
        }

        if (changes.Roots.Count == 0 && changes.Removed.Count == 0)
        {
            return result;
        }

        if (context.Database.CurrentTransaction is null)
        {
            changes.Owned = await context.Database.BeginTransactionAsync(cancellationToken);
        }

        _pending.AddOrUpdate(context, changes);
        return result;
    }

    /// <inheritdoc />
    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is not { } context || !_pending.TryGetValue(context, out var changes))
        {
            return result;
        }

        _pending.Remove(context);
        try
        {
            await AccessRecomputer.RemoveItemsAsync(context, changes.Removed, cancellationToken);
            foreach (var group in changes.Roots.GroupBy(r => (r.ScopeId, r.ItemType)))
            {
                await AccessRecomputer.RecomputeAsync(
                    context, _options, group.Key.ScopeId, group.Key.ItemType, group.Select(r => r.ItemId).ToList(), cancellationToken);
            }

            if (changes.Owned is not null)
            {
                await changes.Owned.CommitAsync(cancellationToken);
            }
        }
        finally
        {
            if (changes.Owned is not null)
            {
                await changes.Owned.DisposeAsync();
            }
        }

        return result;
    }

    /// <inheritdoc />
    public override async Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && _pending.TryGetValue(context, out var changes))
        {
            _pending.Remove(context);
            if (changes.Owned is not null)
            {
                await changes.Owned.DisposeAsync();
            }
        }
    }

    private IEnumerable<EntityEntry> Changed(DbContext context) =>
        context.ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e => _containers.ContainsKey(e.Metadata.ClrType)
                || (e.State == EntityState.Deleted && _options.SecuredOf(e.Metadata.ClrType) is { UsesRecordGrants: true }))
            .ToList();

    /// <summary>The containers the context tracks, with their current parent and scope (a move may not be saved yet).</summary>
    private Dictionary<Guid, (Guid? ParentId, Guid ScopeId)> TrackedNodes(DbContext context) =>
        context.ChangeTracker.Entries()
            .Where(e => e.State != EntityState.Deleted && _containers.ContainsKey(e.Metadata.ClrType))
            .ToDictionary(
                e => (Guid)e.Property(nameof(BaseEntity.Id)).CurrentValue!,
                e => ((Guid?)e.Property(_containers[e.Metadata.ClrType].Parent).CurrentValue,
                    (Guid)e.Property(_containers[e.Metadata.ClrType].Scope).CurrentValue!));

    /// <summary>The new parent exists in the same scope, and is not the container or below it (G4).</summary>
    private static async Task CheckParentAsync(
        DbContext context, ContainerType type, Dictionary<Guid, (Guid? ParentId, Guid ScopeId)> tracked,
        Guid id, Guid scope, Guid? parent, CancellationToken cancellationToken)
    {
        var seen = new HashSet<Guid> { id };
        for (var current = parent; current is Guid p;)
        {
            if (!seen.Add(p))
            {
                throw new InvalidOperationException($"A {type.Singular()} cannot be moved under itself or one of its own.");
            }

            var node = tracked.TryGetValue(p, out var known) ? known : await AccessRecomputer.FindStoredAsync(context, type, p, cancellationToken);
            if (node is null || node.Value.ScopeId != scope)
            {
                throw new InvalidOperationException($"The parent {type.Singular()} is not in the same scope.");
            }

            current = node.Value.ParentId;
        }
    }

    private static string MemberName(LambdaExpression expression)
    {
        var body = expression.Body is UnaryExpression { NodeType: ExpressionType.Convert } convert ? convert.Operand : expression.Body;
        return body is MemberExpression { Expression: ParameterExpression } member
            ? member.Member.Name
            : throw new InvalidOperationException($"A container's parent and scope must be properties of the container: {expression}.");
    }

    private sealed class PendingChanges
    {
        public List<(Guid ScopeId, string ItemType, Guid ItemId)> Roots { get; } = [];

        public List<Guid> Removed { get; } = [];

        public IDbContextTransaction? Owned { get; set; }
    }
}
