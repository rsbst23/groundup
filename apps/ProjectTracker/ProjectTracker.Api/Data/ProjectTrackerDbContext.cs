using GroundUp.Data.Postgres;
using ProjectTracker.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace ProjectTracker.Api.Data;

public class ProjectTrackerDbContext : GroundUpDbContext
{
    public DbSet<TodoItem> TodoItems => Set<TodoItem>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectKey> ProjectKeyHistory => Set<ProjectKey>();

    public ProjectTrackerDbContext(DbContextOptions<ProjectTrackerDbContext> options) : base(options) { }

    /// <summary>
    /// Keeps <see cref="ProjectKey"/> in step with the projects in the same save (GU-113): a new project gets its
    /// first key; a project whose key changed keeps the old key as a row and the new one becomes current.
    /// </summary>
    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        await RecordProjectKeysAsync(cancellationToken);
        return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private async Task RecordProjectKeysAsync(CancellationToken cancellationToken)
    {
        foreach (var entry in ChangeTracker.Entries<Project>().Where(e => e.State is EntityState.Added or EntityState.Modified).ToList())
        {
            var project = entry.Entity;
            if (entry.State == EntityState.Added)
            {
                ProjectKeyHistory.Add(new ProjectKey { TenantId = project.TenantId, Project = project, Key = project.Key, IsCurrent = true });
                continue;
            }

            if (!entry.Property(p => p.Key).IsModified)
            {
                continue;
            }

            var rows = await ProjectKeyHistory.Where(k => k.ProjectId == project.Id).ToListAsync(cancellationToken);
            foreach (var row in rows)
            {
                row.IsCurrent = row.Key == project.Key;
            }

            if (!rows.Any(r => r.Key == project.Key))
            {
                ProjectKeyHistory.Add(new ProjectKey { TenantId = project.TenantId, ProjectId = project.Id, Key = project.Key, IsCurrent = true });
            }
        }
    }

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

        modelBuilder.Entity<Project>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).IsRequired().HasMaxLength(200);
            entity.Property(e => e.Description).HasMaxLength(1000);
            entity.Property(e => e.Key).IsRequired().HasMaxLength(ProjectKeys.MaxLength);
            entity.Property(e => e.AccessLevel).HasConversion<int>().HasDefaultValue(ProjectAccessLevel.Private);
            // GU-113: a name is unique in its organization (the service also compares without case)
            entity.HasIndex(e => new { e.TenantId, e.Name }).IsUnique();
            entity.HasIndex(e => e.TenantId);
            // GU-117: keys are stored in upper case, so a plain unique index ignores case
            entity.HasIndex(e => new { e.TenantId, e.Key }).IsUnique();
        });

        modelBuilder.Entity<ProjectKey>(entity =>
        {
            entity.ToTable("ProjectKeys");
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Key).IsRequired().HasMaxLength(ProjectKeys.MaxLength);
            entity.HasOne(e => e.Project).WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade);
            // GU-113: a key, current or old, belongs to one project of an organization
            entity.HasIndex(e => new { e.TenantId, e.Key }).IsUnique();
            entity.HasIndex(e => e.ProjectId);
        });
    }
}
