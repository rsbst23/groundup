using GroundUp.Auth.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroundUp.Auth.Data.Postgres.Configurations;

/// <summary>
/// EF Core Fluent API configuration for the <see cref="Role"/> entity.
/// </summary>
public class RoleConfiguration : IEntityTypeConfiguration<Role>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Role> builder)
    {
        builder.ToTable("AuthRoles");

        builder.Property(e => e.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(e => e.Description)
            .HasMaxLength(1000);

        builder.Property(e => e.RoleType)
            .HasConversion<int>();

        builder.Property(e => e.IsBuiltIn)
            .HasDefaultValue(false);

        // Roles visible at a scope are those owned on its chain (GU-105)
        builder.HasIndex(e => e.OwnerScopeId);

        // Names are unique per owner scope ignoring case: the unique expression index
        // IX_AuthRoles_Owner_LowerName on ("OwnerLevelId", "OwnerScopeId", lower("Name")) is created
        // with SQL in the ScopedAccess migration (EF cannot express lower(...) in HasIndex).
    }
}
