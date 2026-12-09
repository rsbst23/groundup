namespace GroundUp.Core.Scopes;

/// <summary>
/// Who may become a member of a scope of a level (GU-105, agreed with Rob in task 13). Chosen per level
/// when the application registers it. The rule also decides what happens below when a membership ends.
/// Ignored for System, which has no level above it.
/// </summary>
public enum MembershipRule
{
    /// <summary>
    /// The person must be an Active member of some scope above (any ancestor, up to System). When that
    /// membership ends, the membership here stays while another Active membership above remains.
    /// The default.
    /// </summary>
    AnyAncestor = 0,

    /// <summary>
    /// The person must be an Active member of the scope directly above. When that membership ends, the
    /// membership here ends too.
    /// </summary>
    Parent = 1,

    /// <summary>
    /// Anyone may become a member; nothing above is required, and nothing above ends it. People are
    /// added by invitation (GU-109); until then a direct add is refused.
    /// </summary>
    None = 2
}
