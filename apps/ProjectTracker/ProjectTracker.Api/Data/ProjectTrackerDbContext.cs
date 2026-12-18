using GroundUp.Data.Postgres;
using ProjectTracker.Api.Entities;
using Microsoft.EntityFrameworkCore;

namespace ProjectTracker.Api.Data;

public class ProjectTrackerDbContext : GroundUpDbContext
{
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectKey> ProjectKeyHistory => Set<ProjectKey>();
    public DbSet<Issue> Issues => Set<Issue>();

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
            // GU-92: only the issue numbering moves the counter (IssueRepository, in its own statement). An update
            // copies a DTO without it onto the project, which would reset it and reuse numbers
            if (entry.State == EntityState.Modified)
            {
                var counter = entry.Property(p => p.LastIssueNumber);
                counter.CurrentValue = counter.OriginalValue;
                counter.IsModified = false;
            }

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

        modelBuilder.Entity<Issue>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Title).IsRequired().HasMaxLength(255);
            entity.Property(e => e.Description).HasMaxLength(10_000);
            entity.Property(e => e.Type).HasConversion<int>();
            entity.Property(e => e.Status).HasConversion<int>();
            entity.Property(e => e.Priority).HasConversion<int>();
            entity.Property(e => e.AssigneeName).HasMaxLength(200);
            entity.Property(e => e.ReporterName).IsRequired().HasMaxLength(200);
            entity.Property(e => e.EstimateHours).HasPrecision(7, 1);
            // D5: deleting a project removes its issues for good (the database cascade bypasses the soft delete)
            entity.HasOne(e => e.Project).WithMany().HasForeignKey(e => e.ProjectId).OnDelete(DeleteBehavior.Cascade);
            // D1: a number is used once per project; deleted rows keep theirs, as the index ignores the soft-delete filter
            entity.HasIndex(e => new { e.ProjectId, e.Number }).IsUnique();
            entity.HasIndex(e => new { e.ProjectId, e.Status });
            entity.HasIndex(e => new { e.TenantId, e.AssigneeId });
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
