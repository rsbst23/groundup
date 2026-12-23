using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Data.Postgres.Outbox;
using GroundUp.Security.Core;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroundUp.Security.Data.Postgres;

/// <summary>The <see cref="IAccessGrantUnitOfWork"/> over <typeparamref name="TContext"/>, with its outbox (GU-40).</summary>
/// <typeparam name="TContext">The context that holds the grants.</typeparam>
public sealed class SecurityUnitOfWork<TContext> : DbContextUnitOfWork<TContext>, IAccessGrantUnitOfWork
    where TContext : DbContext
{
    /// <summary>Initializes a new instance of the <see cref="SecurityUnitOfWork{TContext}"/> class.</summary>
    public SecurityUnitOfWork(
        TContext context,
        IUniqueConstraintDetector uniqueConstraintDetector,
        PostgresOutboxStore<TContext> outbox,
        ILogger<SecurityUnitOfWork<TContext>> logger)
        : base(context, uniqueConstraintDetector, outbox, logger)
    {
    }
}
