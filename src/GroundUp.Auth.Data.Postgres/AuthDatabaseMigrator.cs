using GroundUp.Data.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Data.Postgres;

/// <summary>
/// The auth module's <see cref="IDatabaseMigrator"/> (GU-104): the startup migration applies the auth schema with the
/// app's, before the seeders and before traffic, on the auth module's own connection string (the app's database by
/// default, or another one).
/// </summary>
public sealed class AuthDatabaseMigrator : IDatabaseMigrator
{
    private readonly AuthDbContext _context;

    /// <summary>Creates the migrator.</summary>
    public AuthDatabaseMigrator(AuthDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public Task MigrateAsync(CancellationToken cancellationToken = default)
        => _context.Database.MigrateAsync(cancellationToken);
}