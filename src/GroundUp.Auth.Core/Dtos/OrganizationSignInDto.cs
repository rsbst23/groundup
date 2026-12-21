using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// How people sign in to the current enterprise organization (GU-69 part 2): who may join at their first sign-in,
/// and the company's identity provider people are sent to.
/// </summary>
/// <param name="JoinPolicy">Who joins at their first sign-in.</param>
/// <param name="IdentityProviderAlias">
/// The company's identity provider as its alias in the organization's realm; sign-in goes straight to it. Null: the
/// realm's own sign-in page.
/// </param>
/// <param name="ConsoleUrl">The realm's console, where its Tenant Admins connect the provider. Not part of an update.</param>
public sealed record OrganizationSignInDto(JoinPolicy JoinPolicy, string? IdentityProviderAlias, string? ConsoleUrl = null);
