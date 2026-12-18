using FluentValidation;
using GroundUp.Auth.Core.Dtos;

namespace GroundUp.Auth.Core.Validators;

/// <summary>
/// Validates <see cref="CreateEnterpriseOrganizationDto"/> (GU-69): a name of at most 200 characters; a slug of
/// lower-case letters, digits and single hyphens, at most 63 characters because it is a host label (DNS); a
/// well-formed email of at most 320 characters. Reserved slugs and taken ones are checked by the service.
/// </summary>
public sealed class CreateEnterpriseOrganizationDtoValidator : AbstractValidator<CreateEnterpriseOrganizationDto>
{
    /// <summary>Maximum length of the organization's name.</summary>
    public const int MaxNameLength = 200;

    /// <summary>Maximum length of a slug that is a host label (DNS allows 63 characters per label, G3).</summary>
    public const int MaxSlugLength = 63;

    /// <summary>
    /// Initializes a new instance of the <see cref="CreateEnterpriseOrganizationDtoValidator"/> class.
    /// </summary>
    public CreateEnterpriseOrganizationDtoValidator()
    {
        RuleFor(x => x.Name)
            .Must(name => !string.IsNullOrWhiteSpace(name))
            .WithMessage("A name is required.")
            .DependentRules(() =>
                RuleFor(x => x.Name!.Trim())
                    .MaximumLength(MaxNameLength)
                    .WithMessage($"The name must not exceed {MaxNameLength} characters.")
                    .OverridePropertyName(nameof(CreateEnterpriseOrganizationDto.Name)));

        RuleFor(x => x.Slug)
            .Must(slug => !string.IsNullOrWhiteSpace(slug))
            .WithMessage("A slug is required.")
            .DependentRules(() =>
                RuleFor(x => x.Slug!.Trim())
                    .MaximumLength(MaxSlugLength)
                    .WithMessage($"The slug must not exceed {MaxSlugLength} characters (it is the organization's host).")
                    .Matches("^[a-z0-9]+(?:-[a-z0-9]+)*$")
                    .WithMessage("The slug may contain lower-case letters, digits and single hyphens, and cannot start or end with a hyphen.")
                    .OverridePropertyName(nameof(CreateEnterpriseOrganizationDto.Slug)));

        RuleFor(x => x.FirstAdminEmail)
            .Must(email => !string.IsNullOrWhiteSpace(email))
            .WithMessage("The first admin's email is required.")
            .DependentRules(() =>
                RuleFor(x => x.FirstAdminEmail!.Trim())
                    .MaximumLength(CreateInvitationDtoValidator.MaxEmailLength)
                    .WithMessage($"The email must not exceed {CreateInvitationDtoValidator.MaxEmailLength} characters.")
                    .EmailAddress()
                    .WithMessage("The email is not a valid email address.")
                    .OverridePropertyName(nameof(CreateEnterpriseOrganizationDto.FirstAdminEmail)));
    }
}
