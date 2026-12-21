namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// What the holder of an invitation link may see about it before signing in.
/// </summary>
/// <param name="Usable">True when the invitation can still be accepted.</param>
/// <param name="Reason">
/// Why it cannot be used: <c>not_found</c>, <c>revoked</c>, <c>expired</c> or <c>accepted</c>. Null when usable.
/// </param>
/// <param name="OrganizationName">The inviting organization, only when usable.</param>
/// <param name="RoleName">The offered role, only when usable.</param>
/// <param name="OrganizationOrigin">
/// For an enterprise organization's usable invitation (GU-69 part 2): its own address (<c>https://acme.example.com</c>),
/// where the link must be opened; a page on another address sends the browser there. Null otherwise.
/// </param>
public sealed record InvitationLookupDto(bool Usable, string? Reason, string? OrganizationName, string? RoleName, string? OrganizationOrigin = null);
