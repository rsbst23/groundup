using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroundUp.Auth.Data.Postgres.Configurations;

/// <summary>
/// EF Core Fluent API configuration for the <see cref="ClientKey"/> entity (GU-143). The filtered unique indexes are
/// the rotation's safety: at most one New and one Active key per purpose, and one key in use by thumbprint, whatever
/// the number of API instances.
/// </summary>
public class ClientKeyConfiguration : IEntityTypeConfiguration<ClientKey>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<ClientKey> builder)
    {
        builder.ToTable("AuthClientKeys");

        builder.Property(e => e.Kid).IsRequired().HasMaxLength(64);
        builder.Property(e => e.Purpose).HasConversion<int>();
        builder.Property(e => e.Provider).IsRequired().HasMaxLength(64);
        builder.Property(e => e.ProviderReference);
        builder.Property(e => e.Algorithm).IsRequired().HasMaxLength(16);
        builder.Property(e => e.PublicJwk).IsRequired();
        builder.Property(e => e.Thumbprint).IsRequired().HasMaxLength(64);
        builder.Property(e => e.Status).HasConversion<int>();
        builder.Property(e => e.Origin).HasConversion<int>();

        builder.HasIndex(e => e.Kid).IsUnique();

        // Named: two indexes on the same column
        builder.HasIndex(e => e.Purpose, "IX_AuthClientKeys_Purpose_Active")
            .IsUnique()
            .HasFilter($"\"Status\" = {(int)ClientKeyStatus.Active}");

        builder.HasIndex(e => e.Purpose, "IX_AuthClientKeys_Purpose_New")
            .IsUnique()
            .HasFilter($"\"Status\" = {(int)ClientKeyStatus.New}");

        builder.HasIndex(e => e.Thumbprint, "IX_AuthClientKeys_Thumbprint_InUse")
            .IsUnique()
            .HasFilter($"\"Status\" <> {(int)ClientKeyStatus.Retired}");
    }
}
