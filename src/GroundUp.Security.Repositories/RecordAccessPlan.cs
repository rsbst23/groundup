namespace GroundUp.Security.Repositories;

/// <summary>
/// What the record filter needs for one permission, worked out before the query (GU-40): per scope the mode and the
/// feature, the person's pair keys, the allowing and denying policies, and for Two-step the items they may see and
/// those they are denied.
/// </summary>
public sealed record RecordAccessPlan
{
    /// <summary>System access (<see cref="GroundUp.Core.Security.IRecordAccessScope.AsSystem"/>): no filter.</summary>
    public bool IsSystem { get; init; }

    /// <summary>The scopes asked about, with their mode and feature.</summary>
    public IReadOnlyList<ScopeDecision> Scopes { get; init; } = [];

    /// <summary>The person's pair keys, at every scope asked about.</summary>
    public Guid[] PairKeys { get; init; } = [];

    /// <summary>The policies that allow the permission.</summary>
    public Guid[] AllowingPolicies { get; init; } = [];

    /// <summary>The policies that deny the permission.</summary>
    public Guid[] DenyingPolicies { get; init; } = [];

    /// <summary>Two-step: the items with an Allow and no Deny for the person; null for Exists.</summary>
    public Guid[]? VisibleItems { get; init; }

    /// <summary>Two-step: the items with a Deny for the person; null for Exists.</summary>
    public Guid[]? DeniedItems { get; init; }

    /// <summary>The plan for system access.</summary>
    public static RecordAccessPlan System { get; } = new() { IsSystem = true };
}
