using GroundUp.Core.Security;

namespace GroundUp.Security.Repositories;

/// <summary>How one scope's records are filtered for one permission (see <see cref="RecordAccessPlan"/>).</summary>
/// <param name="ScopeId">The scope.</param>
/// <param name="Mode">Its mode for the secured type.</param>
/// <param name="FeatureHeld">The person holds the feature permission there; without it Implied and Explicit show nothing (D1).</param>
public sealed record ScopeDecision(Guid ScopeId, AccessMode Mode, bool FeatureHeld);
