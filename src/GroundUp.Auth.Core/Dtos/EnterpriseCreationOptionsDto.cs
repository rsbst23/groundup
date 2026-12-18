namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Whether the caller may create an enterprise organization now (GU-69), so a client shows the form only when it
/// would be accepted.
/// </summary>
/// <param name="Allowed">Whether a request would get past the who and configured checks.</param>
/// <param name="ReasonCode">
/// Why not: <c>SYSTEM_ADMIN_REQUIRED</c>, <c>EMAIL_NOT_VERIFIED</c>, <c>ENTERPRISE_NOT_CONFIGURED</c> or
/// <c>INVITATION_URL_NOT_CONFIGURED</c>; null when allowed.
/// </param>
/// <param name="AddressPattern">An organization's address with a <c>{slug}</c> placeholder (<c>http://{slug}.localhost:5173</c>), when configured.</param>
public sealed record EnterpriseCreationOptionsDto(bool Allowed, string? ReasonCode, string? AddressPattern);
