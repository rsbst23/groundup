using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroundUp.Audit.Data.Postgres;

/// <summary>The <c>AuditEntries</c> table (GU-39).</summary>
public sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    /// <summary>The longest stored description.</summary>
    public const int MaxDescriptionLength = 1000;

    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Id).ValueGeneratedNever();
        builder.HasIndex(e => e.EventId).IsUnique();
        builder.Property(e => e.UserName).HasMaxLength(200);
        builder.Property(e => e.CorrelationId).HasMaxLength(100);
        builder.Property(e => e.RecordType).HasMaxLength(200);
        builder.Property(e => e.RecordId).HasMaxLength(100);
        builder.Property(e => e.RecordLabel).HasMaxLength(200);
        builder.Property(e => e.Action).HasMaxLength(100).IsRequired();
        builder.Property(e => e.Description).HasMaxLength(MaxDescriptionLength);
        builder.Property(e => e.Values).HasColumnType("jsonb");
        builder.HasIndex(e => new { e.TenantId, e.OccurredAt });
        builder.HasIndex(e => new { e.RecordType, e.RecordId, e.OccurredAt });
        builder.HasIndex(e => e.CorrelationId);
        builder.HasIndex(e => e.UserId);
        // GU-40: the tagged scopes the Audit log asks the reader's visibility for
        builder.HasIndex(e => new { e.TenantId, e.RecordType, e.AccessScopeId });
    }
}