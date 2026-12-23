using Microsoft.EntityFrameworkCore;

namespace GroundUp.Data.Postgres.Outbox;

/// <summary>
/// The outbox's two tables in a database context (GU-125), named after the module, as the other tables:
/// <c>{Module}OutboxEvents</c> and <c>{Module}OutboxDeliveries</c>. Applied in code by the context (it needs the module
/// name), never discovered as a configuration.
/// </summary>
public static class OutboxModel
{
    /// <summary>The longest stored error.</summary>
    public const int MaxErrorLength = 2000;

    /// <summary>A context's module name: its type's name without <c>DbContext</c> (<c>ProjectTrackerDbContext</c> → <c>ProjectTracker</c>).</summary>
    public static string ModuleOf(Type contextType)
    {
        ArgumentNullException.ThrowIfNull(contextType);
        var name = contextType.Name;
        return name.Length > "DbContext".Length && name.EndsWith("DbContext", StringComparison.Ordinal)
            ? name[..^"DbContext".Length]
            : name;
    }

    /// <summary>Maps the outbox's entities to <paramref name="module"/>'s tables.</summary>
    public static void Apply(ModelBuilder modelBuilder, string module)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(module);

        modelBuilder.Entity<OutboxEvent>(builder =>
        {
            builder.ToTable($"{module}OutboxEvents");
            builder.HasKey(e => e.Id);
            builder.Property(e => e.Id).ValueGeneratedNever();
            builder.Property(e => e.Type).HasMaxLength(500).IsRequired();
            builder.Property(e => e.UserName).HasMaxLength(200);
            builder.Property(e => e.CorrelationId).HasMaxLength(100);
            builder.Property(e => e.TraceParent).HasMaxLength(100);
            builder.Property(e => e.RecordType).HasMaxLength(200);
            builder.Property(e => e.RecordId).HasMaxLength(100);
            builder.Property(e => e.RecordLabel).HasMaxLength(200);
            builder.Property(e => e.Content).HasColumnType("jsonb").IsRequired();
            builder.Property(e => e.Status).HasConversion<int>();
            builder.HasMany(e => e.Deliveries).WithOne().HasForeignKey(d => d.EventId).OnDelete(DeleteBehavior.Cascade);
            builder.HasIndex(e => new { e.Status, e.OccurredAt });
            builder.HasIndex(e => new { e.TenantId, e.OccurredAt });
            builder.HasIndex(e => e.CorrelationId);
            // GU-40: the tagged scopes the Events page asks the reader's visibility for
            builder.HasIndex(e => new { e.TenantId, e.RecordType, e.AccessScopeId });
        });

        modelBuilder.Entity<OutboxDelivery>(builder =>
        {
            builder.ToTable($"{module}OutboxDeliveries");
            builder.HasKey(d => d.Id);
            builder.Property(d => d.Id).ValueGeneratedNever();
            builder.Property(d => d.Listener).HasMaxLength(500).IsRequired();
            builder.Property(d => d.Status).HasConversion<int>();
            builder.Property(d => d.LastError).HasMaxLength(MaxErrorLength);
            builder.HasIndex(d => new { d.EventId, d.Listener }).IsUnique();
            builder.HasIndex(d => new { d.Status, d.NextAttemptAt });
        });
    }
}