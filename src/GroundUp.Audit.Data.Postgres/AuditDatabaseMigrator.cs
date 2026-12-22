using GroundUp.Data.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Audit.Data.Postgres;

/// <summary>The audit module's <see cref="IDatabaseMigrator"/> (GU-39): the startup migration runs it after the app's.</summary>
public sealed class AuditDatabaseMigrator : IDatabaseMigrator
{
    private readonly AuditDbContext _context;

    /// <summary>Creates the migrator.</summary>
    public AuditDatabaseMigrator(AuditDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public Task MigrateAsync(CancellationToken cancellationToken = default)
        => _context.Database.MigrateAsync(cancellationToken);
}