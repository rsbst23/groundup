using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Data.Postgres.Outbox;

namespace ProjectTracker.Api.Data;

/// <summary>The <see cref="IProjectTrackerUnitOfWork"/>: the framework's unit of work over <see cref="ProjectTrackerDbContext"/>.</summary>
public sealed class ProjectTrackerUnitOfWork : DbContextUnitOfWork<ProjectTrackerDbContext>, IProjectTrackerUnitOfWork
{
    /// <summary>Creates the unit of work over the scope's context.</summary>
    public ProjectTrackerUnitOfWork(
        ProjectTrackerDbContext context,
        IUniqueConstraintDetector uniqueConstraintDetector,
        PostgresOutboxStore<ProjectTrackerDbContext> outbox,
        ILogger<ProjectTrackerUnitOfWork> logger)
        : base(context, uniqueConstraintDetector, outbox, logger)
    {
    }
}