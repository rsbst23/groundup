using GroundUp.Auth.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroundUp.Auth.Data.Postgres.Configurations;

/// <summary>
/// EF Core Fluent API configuration for the <see cref="User"/> entity.
/// </summary>
public class UserConfiguration : IEntityTypeConfiguration<User>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("AuthUsers");

        // Null for a pending user who has not signed in yet. Unique per realm among users who have
        // (GU-69 part 2): a person is a realm and a sub. Nulls not distinct, so the shared realm (null)
        // counts as one realm.
        builder.Property(e => e.ExternalUserId)
            .HasMaxLength(200);

        builder.HasIndex(e => new { e.RealmName, e.ExternalUserId })
            .IsUnique()
            .AreNullsDistinct(false)
            .HasFilter("\"ExternalUserId\" IS NOT NULL");

        builder.Property(e => e.Email)
            .IsRequired()
            .HasMaxLength(320);

        // The account's realm (GU-69): null for the shared realm
        builder.Property(e => e.RealmName)
            .HasMaxLength(200);

        // Emails are not unique. Lookups by email search one realm and ignore case, through the
        // expression index IX_AuthUsers_RealmName_Email_Lower on ("RealmName", lower("Email")),
        // created in the UsersInRealms migration (EF cannot model expression indexes).

        builder.Property(e => e.MergedIntoUserId);

        builder.Property(e => e.DisplayName)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(e => e.IsActive)
            .HasDefaultValue(true);
    }
}
