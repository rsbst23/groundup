namespace GroundUp.Events.Outbox;

/// <summary>
/// The database transaction in progress and its outbox (GU-125), over an async-local value. A unit of work opens one
/// when it begins a transaction; an event published inside it is written to that outbox in the same transaction, and
/// its immediate listeners run after the commit (<see cref="AfterCommit"/>). A rollback drops that work. A unit of work
/// on the same outbox inside another joins it: the outer one commits and runs the work.
/// </summary>
public sealed class OutboxScope : IDisposable
{
    private static readonly AsyncLocal<OutboxScope?> CurrentScope = new();

    private readonly OutboxScope? _previous;
    private readonly OutboxScope? _joined;
    private readonly List<Func<CancellationToken, Task>> _afterCommit = [];
    private bool _disposed;

    private OutboxScope(IOutboxStore store, OutboxScope? previous, OutboxScope? joined)
    {
        Store = store;
        _previous = previous;
        _joined = joined;
    }

    /// <summary>The transaction in progress, or null outside one.</summary>
    public static OutboxScope? Current => CurrentScope.Value;

    /// <summary>The outbox of the transaction's database context.</summary>
    public IOutboxStore Store { get; }

    /// <summary>Whether this scope joined an outer one on the same outbox (the outer one commits).</summary>
    public bool IsJoined => _joined is not null;

    /// <summary>
    /// Opens a scope for a transaction on <paramref name="store"/>'s context, or joins the current one when it is on the
    /// same outbox. Dispose it when the transaction ends; call <see cref="CompleteAsync"/> after a commit.
    /// </summary>
    public static OutboxScope Begin(IOutboxStore store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var current = CurrentScope.Value;
        if (current is not null && ReferenceEquals(current.Store, store))
            return new OutboxScope(store, null, current.Root);

        var scope = new OutboxScope(store, current, null);
        CurrentScope.Value = scope;
        return scope;
    }

    private OutboxScope Root => _joined ?? this;

    /// <summary>Work to do once the transaction has committed (dropped on a rollback).</summary>
    public void AfterCommit(Func<CancellationToken, Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        Root._afterCommit.Add(work);
    }

    /// <summary>Runs the after-commit work, in order; a joined scope leaves it to the outer one.</summary>
    public async Task CompleteAsync(CancellationToken cancellationToken = default)
    {
        if (IsJoined)
            return;
        var work = _afterCommit.ToList();
        _afterCommit.Clear();
        foreach (var item in work)
            await item(cancellationToken);
    }

    /// <summary>Ends the scope: the previous one (or none) is current again, and work not completed is dropped.</summary>
    public void Dispose()
    {
        if (_disposed)
            return;
        _disposed = true;
        if (IsJoined)
            return;
        _afterCommit.Clear();
        CurrentScope.Value = _previous;
    }
}