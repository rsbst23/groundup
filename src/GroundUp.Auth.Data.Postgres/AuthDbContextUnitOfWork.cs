using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Data.Postgres;

/// <summary>
/// EF Core-based <see cref="IUnitOfWork"/> implementation using <see cref="AuthDbContext"/>.
/// Wraps the delegate in a database transaction. Commits on success, rolls back on failure. Called
/// inside a transaction already, it runs the delegate in that transaction.
/// Unique constraint violations (recognized by <see cref="IUniqueConstraintDetector"/>) are caught
/// and returned as conflict (409) results rather than thrown; the caller is expected to handle retries.
/// </summary>
public sealed class AuthDbContextUnitOfWork : IUnitOfWork
{
    private readonly AuthDbContext _context;
    private readonly IUniqueConstraintDetector _uniqueConstraintDetector;
    private readonly ILogger<AuthDbContextUnitOfWork> _logger;

    public AuthDbContextUnitOfWork(
        AuthDbContext context,
        IUniqueConstraintDetector uniqueConstraintDetector,
        ILogger<AuthDbContextUnitOfWork> logger)
    {
        _context = context;
        _uniqueConstraintDetector = uniqueConstraintDetector;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<OperationResult> ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default)
    {
        // Inside a transaction already (a caller's unit of work): take part in it. The outer unit of
        // work commits or rolls back (GU-105: the membership lock of a grant inside a flow)
        if (_context.Database.CurrentTransaction is not null)
        {
            await operation(cancellationToken);
            return OperationResult.Ok();
        }

        var strategy = _context.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await _context.Database.BeginTransactionAsync(ct);

            try
            {
                await operation(ct);
                await transaction.CommitAsync(ct);
                return OperationResult.Ok();
            }
            catch (DbUpdateException ex) when (_uniqueConstraintDetector.IsUniqueConstraintViolation(ex))
            {
                _logger.LogDebug(ex, "Unique constraint violation during transactional operation");
                await transaction.RollbackAsync(ct);
                return OperationResult.Fail("Unique constraint violation", 409);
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
