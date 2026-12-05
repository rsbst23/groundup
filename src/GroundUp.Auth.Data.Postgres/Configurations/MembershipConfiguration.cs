using GroundUp.Auth.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroundUp.Auth.Data.Postgres.Configurations;

/// <summary>
/// EF Core configuration for <see cref="Membership"/> (table <c>AuthMemberships</c>, GU-105).
/// </summary>
public class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Membership> builder)
    {
        builder.ToTable("AuthMemberships");

        // Null while the membership belongs to a pending user who has not signed in yet.
        builder.Property(e => e.ExternalUserId)
            .HasMaxLength(200);

        // Stored as int: Active = 0, Inactive = 1, Pending = 2.
        builder.Property(e => e.Status)
            .HasConversion<int>();

        // One membership per user and scope
        builder.HasIndex(e => new { e.UserId, e.LevelId, e.ScopeId })
            .IsUnique();

        // The member list of a scope
        builder.HasIndex(e => new { e.ScopeId, e.Status });

        builder.HasOne(m => m.User)
            .WithMany(u => u.Memberships)
            .HasForeignKey(m => m.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        // Restrict: the database refuses to delete a membership that still has memberships below it
        builder.HasOne(m => m.ParentMembership)
            .WithMany()
            .HasForeignKey(m => m.ParentMembershipId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
