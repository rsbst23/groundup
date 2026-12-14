namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A counted scope whose implicit role may apply to the user (GU-116 design §3): if the scope has an
/// implicit role, the user holds it when they qualify at its parent, through an Active membership at
/// <paramref name="ParentScopeId"/> or an assignment held at one of <paramref name="ParentCountedScopeIds"/>.
/// </summary>
/// <param name="ScopeId">The counted scope.</param>
/// <param name="ParentScopeId">Its parent scope.</param>
/// <param name="ParentCountedScopeIds">The scopes whose assignments count at the parent (the parent first).</param>
public sealed record ImplicitGrantCandidate(Guid ScopeId, Guid ParentScopeId, IReadOnlyCollection<Guid> ParentCountedScopeIds);
