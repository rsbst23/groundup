using Microsoft.EntityFrameworkCore;

namespace GroundUp.Audit.Data.Postgres;

/// <summary>
/// The audit module's database context (GU-39): only <c>AuditEntries</c>, with no outbox, soft delete or bootstrap
/// tables. It runs on the app's database by default, or on its own (<c>AddGroundUpAuditPostgres</c>'s connection
/// string), and keeps its migrations in its own history table, <see cref="MigrationsHistoryTable"/>, so they never mix
/// with the app's when the database is shared.
/// </summary>
public sealed class AuditDbContext : DbContext
{
    /// <summary>The table of the audit module's applied migrations.</summary>
    public const string MigrationsHistoryTable = "__AuditMigrationsHistory";

    /// <summary>Creates the context.</summary>
    public AuditDbContext(DbContextOptions<AuditDbContext> options) : base(options)
    {
    }

    /// <summary>The entries.</summary>
    public DbSet<AuditEntry> Entries => Set<AuditEntry>();

    /// <inheritdoc />
    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfiguration(new AuditEntryConfiguration());
}