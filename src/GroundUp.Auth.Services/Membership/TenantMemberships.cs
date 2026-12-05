using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Membership;

/// <summary>
/// GU-105 G10: tenant pickers, <c>/auth/me/tenants</c> and set-tenant's auto-select see Tenant-level
/// memberships only; other levels come from <c>/auth/me/scopes</c>. Until memberships below the
/// tenant exist (task 9), the only other membership is a System Admin's System membership, so this
/// leaves out the System scope.
/// </summary>
internal static class TenantMemberships
{
    /// <summary>The memberships at the Tenant level.</summary>
    /// <param name="memberships">A user's memberships.</param>
    public static List<UserTenantDto> Of(IEnumerable<UserTenantDto> memberships)
        => memberships.Where(m => m.TenantId != ScopeIds.System).ToList();
}
