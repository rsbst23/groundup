using GroundUp.Data.Postgres;
using ProjectTracker.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace ProjectTracker.Api.Data;

public class ProjectTrackerDbContext : GroundUpDbContext
{
    public DbSet<TodoItem> TodoItems => Set<TodoItem>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Workspace> Workspaces => Set<Workspace>();

    public ProjectTrackerDbContext(DbContextOptions<ProjectTrackerDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<TodoItem>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.HasIndex(e => e.TenantId);
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Email).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Phone).HasMaxLength(50);
            entity.HasIndex(e => e.TenantId);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.OrderNumber).IsRequired().HasMaxLength(50);
            entity.Property(e => e.Total).HasPrecision(18, 2);
            entity.Property(e => e.Status).IsRequired().HasMaxLength(50);
            entity.HasOne(e => e.Customer)
                .WithMany(c => c.Orders)
                .HasForeignKey(e => e.CustomerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasIndex(e => e.TenantId);
        });

        modelBuilder.Entity<Workspace>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.Key).IsRequired().HasMaxLength(WorkspaceKeys.MaxLength);
            entity.HasIndex(e => e.TenantId);
            // GU-117: keys are stored in upper case, so a plain unique index ignores case
            entity.HasIndex(e => new { e.TenantId, e.Key }).IsUnique();
        });
    }
}
