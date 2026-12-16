using System.Text.Json;
using GroundUp.Auth.Core.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace GroundUp.Auth.Data.Postgres.Configurations;

/// <summary>
/// EF Core Fluent API configuration for the <see cref="Permission"/> entity.
/// </summary>
public class PermissionConfiguration : IEntityTypeConfiguration<Permission>
{
    /// <inheritdoc />
    public void Configure(EntityTypeBuilder<Permission> builder)
    {
        builder.ToTable("AuthPermissions");

        builder.Property(e => e.Key)
            .IsRequired()
            .HasMaxLength(200);

        builder.HasIndex(e => e.Key)
            .IsUnique();

        builder.Property(e => e.Name)
            .IsRequired()
            .HasMaxLength(200);

        builder.Property(e => e.Description)
            .HasMaxLength(1000);

        builder.Property(e => e.Module)
            .IsRequired()
            .HasMaxLength(100);

        builder.Property(e => e.Resource)
            .IsRequired()
            .HasMaxLength(100)
            .HasDefaultValue(string.Empty);

        builder.Property(e => e.AccessLevel)
            .HasDefaultValue(Core.Enums.PermissionAccessLevel.Read);

        // A list of keys kept as JSON text: the same on every provider (the unit tests run on SQLite), and
        // never filtered on, so a column per key would add nothing
        builder.Property(e => e.Requires)
            .IsRequired()
            .HasDefaultValueSql("'[]'")
            .HasConversion(
                keys => JsonSerializer.Serialize(keys, (JsonSerializerOptions?)null),
                json => JsonSerializer.Deserialize<List<string>>(json, (JsonSerializerOptions?)null) ?? new List<string>(),
                new ValueComparer<List<string>>(
                    (a, b) => a != null && b != null && a.SequenceEqual(b),
                    keys => keys.Aggregate(0, (hash, key) => HashCode.Combine(hash, key.GetHashCode())),
                    keys => keys.ToList()));
    }
}
