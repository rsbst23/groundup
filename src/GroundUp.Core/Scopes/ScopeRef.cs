namespace GroundUp.Core.Scopes;

/// <summary>
/// A scope: a level plus the id of one instance at that level (a tenant, a workspace, or the one
/// System scope, <see cref="ScopeIds.System"/>). Both parts are always set.
/// </summary>
/// <param name="LevelId">The level (see <see cref="Entities.Scopes.ScopeLevel"/>).</param>
/// <param name="ScopeId">The instance at that level.</param>
public readonly record struct ScopeRef(Guid LevelId, Guid ScopeId);
