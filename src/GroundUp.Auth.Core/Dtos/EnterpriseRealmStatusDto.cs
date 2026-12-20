namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// An enterprise organization's realm as its System Admins see it (GU-69 part 2): whether registration has closed, and
/// where its TenantAdmins connect the company's identity provider. The realm's name is not part of it.
/// </summary>
/// <param name="RegistrationClosedAt">When registration closed after the first admin accepted; null while it is open.</param>
/// <param name="ConsoleUrl">The realm's administration console, where its TenantAdmins sign in with their account.</param>
public sealed record EnterpriseRealmStatusDto(DateTime? RegistrationClosedAt, string? ConsoleUrl);
