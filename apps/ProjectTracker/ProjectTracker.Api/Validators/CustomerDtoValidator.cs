using FluentValidation;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Api.Validators;

/// <summary>A customer to create or update (GU-92); the lengths are the columns'.</summary>
public sealed class CustomerDtoValidator : AbstractValidator<CustomerDto>
{
    public CustomerDtoValidator()
    {
        RuleFor(c => c.Name).NotEmpty().MaximumLength(200);
        RuleFor(c => c.Email).NotEmpty().EmailAddress().MaximumLength(200);
        RuleFor(c => c.Phone).MaximumLength(50);
    }
}