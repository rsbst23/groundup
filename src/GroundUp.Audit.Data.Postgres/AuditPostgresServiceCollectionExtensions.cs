using GroundUp.Audit.Core;
using GroundUp.Data.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Audit.Data.Postgres;

/// <summary>Registers the audit module's Postgres storage (GU-39).</summary>
public static class AuditPostgresServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="AuditDbContext"/> on <paramref name="connectionString"/> (the app's for the same database, or
    /// another for a database of its own), <see cref="IAuditRepository"/>, and its migrator, which the startup migration
    /// runs (after the app's when this is called after <c>AddGroundUpPostgres</c>; either order works).
    /// </summary>
    public static IServiceCollection AddGroundUpAuditPostgres(this IServiceCollection services, string connectionString)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        services.AddDbContext<AuditDbContext>(options => Configure(options, connectionString));
        services.AddScoped<IAuditRepository, PostgresAuditRepository>();
        services.AddScoped<IDatabaseMigrator, AuditDatabaseMigrator>();
        return services;
    }

    /// <summary>The context's options on <paramref name="connectionString"/> (the design-time factory and tests use them too).</summary>
    public static DbContextOptions<AuditDbContext> Options(string connectionString)
    {
        var builder = new DbContextOptionsBuilder<AuditDbContext>();
        Configure(builder, connectionString);
        return builder.Options;
    }

    private static void Configure(DbContextOptionsBuilder options, string connectionString)
        => options.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(AuditDbContext.MigrationsHistoryTable));
}