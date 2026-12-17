namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// A person of a scope as anyone who may open the scope sees them (GU-92): an id to refer to them and a
/// name to show, never an email address. For pickers such as "assign to".
/// </summary>
/// <param name="UserId">The user identifier.</param>
/// <param name="DisplayName">The name to show: the display name, or the part of the email before <c>@</c> when there is none.</param>
public sealed record ScopePersonDto(Guid UserId, string DisplayName);
