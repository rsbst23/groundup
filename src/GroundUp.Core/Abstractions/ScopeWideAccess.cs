namespace GroundUp.Core.Abstractions;

/// <summary>What the caller may see or change of something kept system-wide (GU-125, GU-39): all of it, one organization's, or none.</summary>
/// <param name="All">Everything, the system's own included.</param>
/// <param name="TenantId">The organization whose part, when not <paramref name="All"/>; null with neither is none.</param>
public readonly record struct ScopeWideAccess(bool All, Guid? TenantId)
{
    /// <summary>Nothing.</summary>
    public static ScopeWideAccess None => new(false, null);

    /// <summary>Everything.</summary>
    public static ScopeWideAccess Everything => new(true, null);

    /// <summary>One organization's part.</summary>
    public static ScopeWideAccess Of(Guid tenantId) => new(false, tenantId);

    /// <summary>Whether anything is allowed.</summary>
    public bool Any => All || TenantId is not null;

    /// <summary>Whether a thing of <paramref name="tenantId"/> (null: the system's) is allowed.</summary>
    public bool Allows(Guid? tenantId) => All || (TenantId is { } own && tenantId == own);
}