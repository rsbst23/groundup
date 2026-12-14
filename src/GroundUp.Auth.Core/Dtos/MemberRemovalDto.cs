namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// The outcome of removing a member from a scope (GU-116).
/// </summary>
/// <param name="KeepsImplicitRole">
/// The person still holds the scope's implicit role as a member of its parent scope, so they keep
/// that access (as in Jira, an open project cannot shut out one member of the site).
/// </param>
public sealed record MemberRemovalDto(bool KeepsImplicitRole);
