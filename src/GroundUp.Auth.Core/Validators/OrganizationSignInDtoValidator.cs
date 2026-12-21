using FluentValidation;
using GroundUp.Auth.Core.Dtos;

namespace GroundUp.Auth.Core.Validators;

/// <summary>
/// Validates <see cref="OrganizationSignInDto"/> (GU-69 part 2): a known join policy, and an identity provider alias
/// (when set) of at most 100 letters, digits, dots, hyphens and underscores, as Keycloak names its providers.
/// Whether the provider exists is not checked: an alias that names none falls back to the realm's sign-in page.
/// </summary>
public sealed class OrganizationSignInDtoValidator : AbstractValidator<OrganizationSignInDto>
{
    /// <summary>Maximum length of an alias (the column's).</summary>
    public const int MaxAliasLength = 100;

    /// <summary>
    /// Initializes a new instance of the <see cref="OrganizationSignInDtoValidator"/> class.
    /// </summary>
    public OrganizationSignInDtoValidator()
    {
        RuleFor(x => x.JoinPolicy)
            .IsInEnum()
            .WithMessage("Choose who may join: Open or Pre-registered only.");

        When(x => !string.IsNullOrWhiteSpace(x.IdentityProviderAlias), () =>
            RuleFor(x => x.IdentityProviderAlias!.Trim())
                .MaximumLength(MaxAliasLength)
                .WithMessage($"The alias must not exceed {MaxAliasLength} characters.")
                .Matches("^[A-Za-z0-9._-]+$")
                .WithMessage("The alias has letters, digits, dots, hyphens and underscores only, as in Keycloak's Identity providers list.")
                .OverridePropertyName(nameof(OrganizationSignInDto.IdentityProviderAlias)));
    }
}
