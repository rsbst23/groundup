namespace GroundUp.Core.Security;

/// <summary>One scope's rule in a <see cref="RecordVisibility"/>.</summary>
/// <param name="ScopeId">The scope.</param>
/// <param name="Mode">The secured type's mode there.</param>
/// <param name="FeatureHeld">The reader holds the type's read permission there.</param>
public sealed record ScopeVisibility(Guid ScopeId, AccessMode Mode, bool FeatureHeld);
