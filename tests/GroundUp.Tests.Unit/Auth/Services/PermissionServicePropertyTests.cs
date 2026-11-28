using FsCheck;
using FsCheck.Xunit;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services;
using GroundUp.Tests.Unit.Auth.TestHelpers;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// Property-based tests for <see cref="PermissionService"/> in the current tenant.
/// Feature: phase-9c-permission-service (Properties 1 and 3), GU-103 (Properties 2 and 4).
/// </summary>
[Trait("Category", "Property")]
public sealed class PermissionServicePropertyTests
{
    private static readonly string[] Keys = ["read", "write", "delete", "manage", "view", "create", "update", "admin"];

    /// <summary>
    /// Property 1: with Allow grants only, GetUserPermissionsAsync returns exactly the union of the
    /// keys of every role and policy of the current tenant.
    /// **Validates: Requirements 1.1, 1.2, 1.3, 1.4**
    /// </summary>
    [Property(MaxTest = 100)]
    public Property PermissionResolution_ProducesCorrectUnion()
        => Prop.ForAll(GrantsArbitrary(denyShare: 0), grants =>
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var rows = grants.Select(g => g.ToGrant(tenantId)).ToArray();

            var result = Resolve(userId, tenantId, (userId, rows));

            var expected = rows.Select(r => r.PermissionKey!).ToHashSet(StringComparer.Ordinal);
            return result.SetEquals(expected).ToProperty();
        });

    /// <summary>
    /// Property 2 (GU-103): grants held in another tenant never count in the current tenant.
    /// </summary>
    [Property(MaxTest = 100)]
    public Property GrantsOfOtherTenants_NeverCount()
        => Prop.ForAll(GrantsArbitrary(denyShare: 0), grants =>
        {
            var tenantId = Guid.NewGuid();
            var otherTenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var rows = grants.Select(g => g.ToGrant(otherTenantId)).ToArray();

            var result = Resolve(userId, tenantId, (userId, rows));

            return (result.Count == 0).ToProperty();
        });

    /// <summary>
    /// Property 3: each key appears once, however many roles and policies grant it.
    /// **Validates: Requirements 1.6**
    /// </summary>
    [Property(MaxTest = 100)]
    public Property PermissionSet_DeduplicationInvariant()
        => Prop.ForAll(GrantsArbitrary(denyShare: 0), grants =>
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var rows = grants.Concat(grants.Select(g => g with { Role = g.Role + "-copy" })).Select(g => g.ToGrant(tenantId)).ToArray();

            var result = Resolve(userId, tenantId, (userId, rows));

            return (result.Count == rows.Select(r => r.PermissionKey).Distinct(StringComparer.Ordinal).Count()).ToProperty();
        });

    /// <summary>
    /// Property 4 (GU-103): the held keys are the allowed keys minus every denied key, and every
    /// denied key is refused, whatever role or policy the Allow comes from.
    /// </summary>
    [Property(MaxTest = 200)]
    public Property DenyWins_OverAnyAllow()
        => Prop.ForAll(GrantsArbitrary(denyShare: 3), grants =>
        {
            var tenantId = Guid.NewGuid();
            var userId = Guid.NewGuid();
            var rows = grants.Select(g => g.ToGrant(tenantId)).ToArray();
            var kit = new PermissionServiceKit(tenantId);
            kit.GivenGrants(userId, rows);
            var sut = kit.Create();

            var held = sut.GetUserPermissionsAsync(userId).GetAwaiter().GetResult();

            var denied = rows.Where(r => r.Effect == PermissionEffect.Deny).Select(r => r.PermissionKey!).ToHashSet(StringComparer.Ordinal);
            var allowed = rows.Where(r => r.Effect == PermissionEffect.Allow).Select(r => r.PermissionKey!).ToHashSet(StringComparer.Ordinal);
            allowed.ExceptWith(denied);

            var deniedRefused = denied.All(k => !sut.HasPermissionAsync(userId, k).GetAwaiter().GetResult());
            return (held.SetEquals(allowed) && deniedRefused).ToProperty();
        });

    // --- Helpers and arbitraries ---

    private static HashSet<string> Resolve(Guid userId, Guid tenantId, (Guid UserId, PermissionGrantDto[] Rows) grants)
    {
        var kit = new PermissionServiceKit(tenantId);
        kit.GivenGrants(grants.UserId, grants.Rows);
        return kit.Create().GetUserPermissionsAsync(userId).GetAwaiter().GetResult();
    }

    /// <summary>Grants over up to 4 roles and 3 policies; one in <paramref name="denyShare"/>+1 is a Deny (none for 0).</summary>
    private static Arbitrary<GrantSpec[]> GrantsArbitrary(int denyShare)
    {
        var grant =
            from role in Gen.Choose(1, 4)
            from policy in Gen.Choose(1, 3)
            from key in Gen.Elements(Keys)
            from roll in Gen.Choose(0, denyShare)
            select new GrantSpec($"Role{role}", $"Policy{role}.{policy}", key, denyShare > 0 && roll == 0 ? PermissionEffect.Deny : PermissionEffect.Allow);

        return Gen.Sized(size => Gen.ArrayOf(Math.Min(size, 24), grant)).ToArbitrary();
    }

    private sealed record GrantSpec(string Role, string Policy, string Key, PermissionEffect Effect)
    {
        public PermissionGrantDto ToGrant(Guid tenantId) => Effect == PermissionEffect.Deny
            ? PermissionServiceKit.Deny(tenantId, Key, Role, Policy)
            : PermissionServiceKit.Allow(tenantId, Key, Role, Policy);
    }
}
