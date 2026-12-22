using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GroundUp.Audit.Data.Postgres;

/// <summary>
/// Design-time factory for <see cref="AuditDbContext"/>, used by EF Core's migration tooling. Its connection string comes
/// from the <c>GROUNDUP_DESIGN_CONNECTION</c> environment variable, as auth's; it is never used at runtime.
/// </summary>
public sealed class AuditDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AuditDbContext>
{
    /// <summary>The environment variable with the design-time connection string.</summary>
    public const string ConnectionVariable = "GROUNDUP_DESIGN_CONNECTION";

    /// <inheritdoc />
    public AuditDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Set {ConnectionVariable} to a Postgres connection string to run the EF Core tools for AuditDbContext " +
                "(for example Host=localhost;Database=my_app;Username=my_app;Password=...).");
        }
        return new AuditDbContext(AuditPostgresServiceCollectionExtensions.Options(connectionString));
    }
}