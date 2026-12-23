using FluentValidation;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;

namespace ProjectTracker.Api.Validators;

/// <summary>An area to create or change (GU-40); the service trims the name first. The length is the column's.</summary>
public sealed class AreaDtoValidator : AbstractValidator<AreaDto>
{
    public AreaDtoValidator()
    {
        RuleFor(a => a.Name).NotEmpty().MaximumLength(Area.NameMaxLength);
        RuleFor(a => a.Order).GreaterThanOrEqualTo(0);
    }
}
