using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Data.Postgres.Outbox;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Data.Postgres;

/// <summary>
/// The <see cref="IUnitOfWork"/> of <see cref="AuthDbContext"/>: a <see cref="DbContextUnitOfWork{TContext}"/> (GU-125),
/// so a transaction here also stores its events in auth's outbox (<c>AuthOutboxEvents</c>). Called inside a transaction
/// already, it runs the delegate in that transaction. Unique constraint violations are returned as conflict (409)
/// results rather than thrown; the caller is expected to handle retries.
/// </summary>
public sealed class AuthDbContextUnitOfWork : DbContextUnitOfWork<AuthDbContext>
{
    /// <summary>Creates the unit of work over the scope's auth context.</summary>
    public AuthDbContextUnitOfWork(
        AuthDbContext context,
        IUniqueConstraintDetector uniqueConstraintDetector,
        PostgresOutboxStore<AuthDbContext> outbox,
        ILogger<AuthDbContextUnitOfWork> logger)
        : base(context, uniqueConstraintDetector, outbox, logger)
    {
    }
}