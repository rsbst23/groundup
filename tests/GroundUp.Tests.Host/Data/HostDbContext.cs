using GroundUp.Data.Postgres;
using GroundUp.Tests.Host.Teams;
using GroundUp.Tests.Host.TestItems;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Host.Data;

/// <summary>
/// The test host's context: the framework's tables (settings, scope levels, bootstrap state, from
/// <see cref="GroundUpDbContext"/>) and the host's test entities.
/// </summary>
public sealed class HostDbContext : GroundUpDbContext
{
    public HostDbContext(DbContextOptions<HostDbContext> options) : base(options) { }

    public DbSet<TestItem> TestItems => Set<TestItem>();

    public DbSet<Team> Teams => Set<Team>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<TestItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Code).HasMaxLength(50);
            entity.Property(e => e.Amount).HasPrecision(18, 2);
            entity.HasIndex(e => e.TenantId);
        });

        modelBuilder.Entity<Team>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.Key).HasMaxLength(10);
            entity.HasIndex(e => e.TenantId);
            entity.HasIndex(e => new { e.TenantId, e.Key }).IsUnique().HasFilter("\"Key\" IS NOT NULL");
        });
    }
}