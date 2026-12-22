using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres.Outbox;
using GroundUp.Events.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroundUp.Data.Postgres;

/// <summary>
/// The <see cref="IUnitOfWork"/> of a database context (GU-125; was auth's alone). Wraps the operation in a transaction:
/// commits on success, rolls back on a failed result or an exception. Called inside a transaction already, it runs the
/// operation in that one. While its transaction is open it is the context's <see cref="OutboxScope"/>: an event published
/// in it is stored in the context's outbox in the same transaction, and the event's immediate listeners run after the
/// commit (never on a rollback). Unique constraint violations (recognized by <see cref="IUniqueConstraintDetector"/>) are
/// returned as conflict (409) results rather than thrown.
/// </summary>
/// <typeparam name="TContext">The database context.</typeparam>
public class DbContextUnitOfWork<TContext> : IUnitOfWork where TContext : DbContext
{
    private readonly TContext _context;
    private readonly IUniqueConstraintDetector _uniqueConstraintDetector;
    private readonly PostgresOutboxStore<TContext> _outbox;
    private readonly ILogger _logger;

    /// <summary>Creates the unit of work over the scope's context.</summary>
    public DbContextUnitOfWork(
        TContext context,
        IUniqueConstraintDetector uniqueConstraintDetector,
        PostgresOutboxStore<TContext> outbox,
        ILogger<DbContextUnitOfWork<TContext>> logger)
        : this(context, uniqueConstraintDetector, outbox, (ILogger)logger)
    {
    }

    /// <summary>For a derived unit of work that logs under its own category.</summary>
    protected DbContextUnitOfWork(
        TContext context,
        IUniqueConstraintDetector uniqueConstraintDetector,
        PostgresOutboxStore<TContext> outbox,
        ILogger logger)
    {
        _context = context;
        _uniqueConstraintDetector = uniqueConstraintDetector;
        _outbox = outbox;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult> ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        var result = await ExecuteInTransactionAsync(async ct =>
        {
            await operation(ct);
            return OperationResult<bool>.Ok(true);
        }, cancellationToken);
        return result.Success ? OperationResult.Ok() : result.AsFailure();
    }

    /// <inheritdoc />
    public async Task<OperationResult<T>> ExecuteInTransactionAsync<T>(
        Func<CancellationToken, Task<OperationResult<T>>> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        // Inside a transaction already (a caller's unit of work): take part in it. The outer unit of work commits or
        // rolls back (GU-105: the membership lock of a grant inside a flow), and runs the after-commit work
        if (_context.Database.CurrentTransaction is not null)
            return await operation(cancellationToken);

        var strategy = _context.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(ct);
            using var scope = OutboxScope.Begin(_outbox);
            try
            {
                var result = await operation(ct);
                if (!result.Success)
                {
                    await transaction.RollbackAsync(ct);
                    return result;
                }
                await transaction.CommitAsync(ct);
                await scope.CompleteAsync(ct);
                return result;
            }
            catch (DbUpdateException ex) when (_uniqueConstraintDetector.IsUniqueConstraintViolation(ex))
            {
                _logger.LogDebug(ex, "Unique constraint violation during transactional operation");
                await transaction.RollbackAsync(ct);
                return OperationResult<T>.Fail("Unique constraint violation", 409);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unhandled exception during transactional operation, rolling back");
                await transaction.RollbackAsync(ct);
                throw;
            }
        }, cancellationToken);
    }
}