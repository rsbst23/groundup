using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Constants;

namespace GroundUp.Auth.Core.Permissions;

/// <summary>
/// The 2 permissions that guard the stored events (GU-125): reading them and retrying a failed delivery. Held at an
/// organization they cover that organization's events; at the system, every event. The key strings are in
/// <see cref="EventsPermissionKeys"/>, which the events service shares.
/// </summary>
public sealed class EventsPermissionDefinitions : IPermissionDefinitionProvider
{
    private const string ListNote = "A permission's name and description, shown in lists and tooltips while someone builds a policy. ";
    private const string EventTerm = "An \"event\" is a record that something happened in the app (an issue was changed, a member was added), kept so that other parts of the app, such as the audit log, can respond to it. ";
    private const string DeliveryTerm = "A \"delivery\" is one part of the app receiving an event; a failed one is tried again later. ";
    private const string KeyTerm = "Do not translate the permission key (for example events.read).";

    private static readonly IReadOnlyList<PermissionDefinition> Definitions =
    [
        new(EventsPermissionKeys.Read, "Read Events",
            "Lets someone see the organization's events on the Events page: what happened, to which record, who caused it and when, its content, and whether each part of the app that responds to it has received it. Held at the system, it covers every organization's events and the system's own. Does not allow retrying or dismissing a failed delivery (Retry Events).",
            ListNote + EventTerm + DeliveryTerm + KeyTerm,
            PermissionAccessLevel.Read, []),
        new(EventsPermissionKeys.Retry, "Retry Events",
            "Lets someone retry a failed delivery of an event now, or dismiss it, from the Events page. Does not allow seeing events (Read Events), and is usually held with it.",
            ListNote + EventTerm + DeliveryTerm + "\"Retry\" tries the delivery again; \"dismiss\" gives up on it. " + KeyTerm,
            PermissionAccessLevel.Write, [EventsPermissionKeys.Read]),
    ];

    /// <inheritdoc />
    public IReadOnlyList<PermissionDefinition> GetDefinitions() => Definitions;
}