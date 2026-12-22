namespace GroundUp.Core.Abstractions;

/// <summary>Which stored events the caller may see or retry (GU-125): all of them, one organization's, or none.</summary>
/// <param name="All">Every event, system events included.</param>
/// <param name="TenantId">The organization whose events, when not <paramref name="All"/>; null with neither is none.</param>
public readonly record struct EventsAccess(bool All, Guid? TenantId)
{
    /// <summary>No event.</summary>
    public static EventsAccess None => new(false, null);

    /// <summary>Every event.</summary>
    public static EventsAccess Everything => new(true, null);

    /// <summary>One organization's events.</summary>
    public static EventsAccess Of(Guid tenantId) => new(false, tenantId);

    /// <summary>Whether any event is allowed.</summary>
    public bool Any => All || TenantId is not null;

    /// <summary>Whether an event of <paramref name="tenantId"/> (null: a system event) is allowed.</summary>
    public bool Allows(Guid? tenantId) => All || (TenantId is { } own && tenantId == own);
}