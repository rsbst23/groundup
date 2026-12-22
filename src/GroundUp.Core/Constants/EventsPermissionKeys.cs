namespace GroundUp.Core.Constants;

/// <summary>
/// The permission keys that guard the stored events (GU-125), shared by the events service and the auth module's
/// authorizer. Held at an organization they cover its events; at the system, every event. The definitions (names,
/// descriptions) are in the auth module.
/// </summary>
public static class EventsPermissionKeys
{
    /// <summary>See the stored events, their content and each listener's delivery.</summary>
    public const string Read = "events.read";

    /// <summary>Retry or dismiss a failed delivery.</summary>
    public const string Retry = "events.retry";
}