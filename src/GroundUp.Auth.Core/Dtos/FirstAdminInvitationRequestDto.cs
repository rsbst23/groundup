namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Request to invite a new first admin to an enterprise organization after its invitation was revoked (GU-69).
/// </summary>
/// <param name="Email">Who is invited (required).</param>
public sealed record FirstAdminInvitationRequestDto(string? Email);
