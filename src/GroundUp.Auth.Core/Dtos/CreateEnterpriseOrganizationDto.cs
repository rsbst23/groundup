namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// Request to create an enterprise organization (GU-69): it gets its own identity provider realm, and its first
/// admin is invited by email.
/// </summary>
/// <param name="Name">The organization's name (required, at most 200 characters).</param>
/// <param name="Slug">
/// Its slug (required): its host is <c>{slug}.{default domain}</c>, so it is never changed to a free one when taken.
/// </param>
/// <param name="FirstAdminEmail">Who is invited as its first admin (required). A self-service creator gives their own.</param>
public sealed record CreateEnterpriseOrganizationDto(string? Name, string? Slug, string? FirstAdminEmail);
