using GroundUp.Data.Postgres;
using GroundUp.Security.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Security.Data.Postgres;

/// <summary>
/// The object-level security tables in a database context (GU-40, D11), named after the module as the outbox's are:
/// <c>{Module}AccessGrants</c>, <c>{Module}EffectiveGrants</c> and <c>{Module}AccessRecomputes</c>. Any context that holds secured records applies it:
/// the app's, or each case's. The app adds the migration. No foreign keys: roles and policies may live in another
/// context, and the items are of the app's types.
/// </summary>
public static class SecurityModel
{
    /// <summary>The longest stored item type name.</summary>
    public const int MaxItemTypeLength = 200;

    /// <summary>Maps the security entities to <paramref name="module"/>'s tables.</summary>
    public static void Apply(ModelBuilder modelBuilder, string module)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        ArgumentException.ThrowIfNullOrWhiteSpace(module);

        modelBuilder.Entity<AccessGrant>(builder =>
        {
            builder.ToTable($"{module}AccessGrants");
            builder.HasKey(g => g.Id);
            builder.Property(g => g.Id).HasValueGenerator<UuidV7ValueGenerator>();
            builder.Property(g => g.ItemType).HasMaxLength(MaxItemTypeLength).IsRequired();
            builder.Property(g => g.CreatedBy).HasMaxLength(200);
            builder.Property(g => g.UpdatedBy).HasMaxLength(200);
            builder.HasIndex(g => new { g.ItemType, g.ItemId, g.RoleId, g.PolicyId }).IsUnique();
            builder.HasIndex(g => new { g.TenantId, g.ScopeId });
            builder.HasIndex(g => g.RoleId);
            builder.HasIndex(g => g.PolicyId);
        });

        modelBuilder.Entity<EffectiveGrant>(builder =>
        {
            builder.ToTable($"{module}EffectiveGrants");
            builder.HasKey(e => new { e.ItemId, e.PairKey, e.PolicyId });
            // Two-step's first step: the items of the person's pair keys and the policies
            builder.HasIndex(e => new { e.PairKey, e.PolicyId, e.ItemId });
            builder.HasIndex(e => e.SourceItemId);
            builder.HasIndex(e => e.ScopeId);
        });

        // Grant changes waiting to be applied where the recompute is Deferred
        modelBuilder.Entity<AccessRecompute>(builder =>
        {
            builder.ToTable($"{module}AccessRecomputes");
            builder.HasKey(r => r.Id);
            builder.Property(r => r.Id).HasValueGenerator<UuidV7ValueGenerator>();
            builder.Property(r => r.ItemType).HasMaxLength(MaxItemTypeLength).IsRequired();
            builder.Property(r => r.RequestedBy).HasMaxLength(200);
            builder.Property(r => r.Status).HasConversion<int>();
            builder.HasIndex(r => new { r.ScopeId, r.Status });
        });
    }
}
