using GroundUp.Auth.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroundUp.Auth.Data.Postgres.Configurations;

/// <summary>
/// EF Core configuration for <see cref="ScopeImplicitRole"/> (table <c>AuthScopeImplicitRoles</c>, GU-116).
/// </summary>
public sealed class ScopeImplicitRoleConfiguration : IEntityTypeConfiguration<ScopeImplicitRole>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ScopeImplicitRole> builder)
    {
        builder.ToTable("AuthScopeImplicitRoles");

        // At most one implicit role per scope
        builder.HasIndex(e => new { e.LevelId, e.ScopeId })
            .IsUnique();

        // The children list: the scopes under a parent that have an implicit role
        builder.HasIndex(e => new { e.ParentScopeId, e.LevelId });

        // Restrict: a role used as an implicit role cannot be deleted
        builder.HasOne(e => e.Role)
            .WithMany()
            .HasForeignKey(e => e.RoleId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
