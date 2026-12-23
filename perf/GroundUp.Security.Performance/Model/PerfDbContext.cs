using Microsoft.EntityFrameworkCore;

namespace GroundUp.Security.Performance.Model;

/// <summary>
/// The prototype tables. Secondary indexes on <c>Records</c> are created after the data is loaded
/// (<see cref="PerfSchema.CreateRecordIndexesSql"/>), so loading millions of rows stays fast.
/// </summary>
public sealed class PerfDbContext(DbContextOptions<PerfDbContext> options) : DbContext(options)
{
    public DbSet<PerfRecord> Records => Set<PerfRecord>();
    public DbSet<PerfContainer> Containers => Set<PerfContainer>();
    public DbSet<PerfGrant> Grants => Set<PerfGrant>();
    public DbSet<PerfEffectiveGrant> EffectiveGrants => Set<PerfEffectiveGrant>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PerfRecord>(b =>
        {
            b.ToTable("Records");
            b.HasKey(r => r.Id);
            b.Property(r => r.Title).HasMaxLength(200);
        });
        modelBuilder.Entity<PerfContainer>(b =>
        {
            b.ToTable("Containers");
            b.HasKey(c => c.Id);
            b.HasIndex(c => c.ScopeId);
        });
        modelBuilder.Entity<PerfGrant>(b =>
        {
            b.ToTable("AccessGrants");
            b.HasKey(g => g.Id);
            b.HasIndex(g => new { g.ItemId, g.RoleId, g.PolicyId }).IsUnique();
            b.HasIndex(g => g.ScopeId);
        });
        modelBuilder.Entity<PerfEffectiveGrant>(b =>
        {
            b.ToTable("EffectiveGrants");
            b.HasKey(e => new { e.ItemId, e.PairKey, e.PolicyId });
            b.HasIndex(e => new { e.PairKey, e.PolicyId, e.ItemId });
            b.HasIndex(e => new { e.ScopeId, e.RoleId, e.ItemId });
            b.HasIndex(e => e.SourceItemId);
        });
    }
}
