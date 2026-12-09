using GroundUp.Core.Entities.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroundUp.Data.Postgres.Configurations.Scopes;

/// <summary>
/// EF Core Fluent API configuration for the <see cref="ScopeLevel"/> entity.
/// </summary>
public class ScopeLevelConfiguration : IEntityTypeConfiguration<ScopeLevel>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ScopeLevel> builder)
    {
        builder.ToTable("ScopeLevels");

        builder.Property(e => e.Key)
            .IsRequired()
            .HasMaxLength(50);

        builder.HasIndex(e => e.Key)
            .IsUnique();

        builder.Property(e => e.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(e => e.Description)
            .HasMaxLength(500);

        builder.HasOne(e => e.ParentLevel)
            .WithMany()
            .HasForeignKey(e => e.ParentLevelId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Property(e => e.MembershipRule)
            .HasConversion<int>();

        builder.Property(e => e.DisplayOrder)
            .HasDefaultValue(0);
    }
}
