using GroundUp.Auth.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroundUp.Auth.Data.Postgres.Configurations;

/// <summary>
/// EF Core Fluent API configuration for the <see cref="Policy"/> entity.
/// </summary>
public class PolicyConfiguration : IEntityTypeConfiguration<Policy>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Policy> builder)
    {
        builder.ToTable("AuthPolicies");

        builder.Property(e => e.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(e => e.Description)
            .HasMaxLength(1000);

        // Policies visible at a scope are those owned on its chain (GU-105)
        builder.HasIndex(e => e.OwnerScopeId);

        // Names are unique per owner scope ignoring case. The expression index
        // IX_AuthPolicies_Owner_LowerName on ("OwnerLevelId", "OwnerScopeId", lower("Name")) is created
        // in the ScopedAccess migration (EF cannot express it).
    }
}
