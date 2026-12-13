using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GroundUp.Auth.Data.Postgres;

/// <summary>
/// Design-time factory for AuthDbContext, used by EF Core's migration tooling. Its connection string
/// comes from the <c>GROUNDUP_DESIGN_CONNECTION</c> environment variable (GroundUp names no database,
/// GU-115); it is never used at runtime.
/// </summary>
public sealed class AuthDbContextDesignTimeFactory : IDesignTimeDbContextFactory<AuthDbContext>
{
    /// <summary>The environment variable with the design-time connection string.</summary>
    public const string ConnectionVariable = "GROUNDUP_DESIGN_CONNECTION";

    /// <inheritdoc />
    public AuthDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<AuthDbContext>();
        var connectionString = Environment.GetEnvironmentVariable(ConnectionVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                $"Set {ConnectionVariable} to a Postgres connection string to run the EF Core tools for AuthDbContext " +
                "(for example Host=localhost;Database=my_app;Username=my_app;Password=...).");
        }

        optionsBuilder.UseNpgsql(connectionString);
        return new AuthDbContext(optionsBuilder.Options);
    }
}
