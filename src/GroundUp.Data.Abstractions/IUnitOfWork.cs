using GroundUp.Core.Results;

namespace GroundUp.Data.Abstractions;

/// <summary>
/// Provides transactional execution of multiple repository operations.
/// The consuming code passes a delegate containing the operations to execute
/// within a single database transaction. Commits on success, rolls back on failure.
/// <para>
/// An event published inside the transaction is stored in it when the app uses the outbox (GU-125), and its
/// immediate listeners run after the commit.
/// </para>
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Executes the provided delegate within a database transaction.
    /// Commits on success, rolls back on failure.
    /// </summary>
    /// <param name="operation">The async delegate containing operations to execute in a transaction.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A success result on commit, or a failure result on rollback.</returns>
    Task<OperationResult> ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Executes <paramref name="operation"/> within a database transaction and returns its result (GU-125): commits when
    /// it succeeds, rolls back when it returns a failure or throws. Called inside a transaction already, it runs in that
    /// one, and the outer call commits or rolls back.
    /// </summary>
    /// <typeparam name="T">The result's data type.</typeparam>
    /// <param name="operation">The operations, returning the result to pass on.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The operation's result, or a 409 failure for a unique constraint violation.</returns>
    Task<OperationResult<T>> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<OperationResult<T>>> operation,
        CancellationToken cancellationToken = default);
}