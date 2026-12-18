using FluentValidation;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Api.Validators;

/// <summary>An issue to create or update (GU-92, R1.3); the service trims the title first. The lengths are the columns'.</summary>
public sealed class IssueDtoValidator : AbstractValidator<IssueDto>
{
    public IssueDtoValidator()
    {
        RuleFor(i => i.Title).NotEmpty().MaximumLength(255);
        RuleFor(i => i.Description).MaximumLength(10_000);
        RuleFor(i => i.Type).IsInEnum();
        RuleFor(i => i.Status).IsInEnum();
        RuleFor(i => i.Priority).IsInEnum();
        RuleFor(i => i.EstimateHours)
            .InclusiveBetween(0, 10_000)
            .PrecisionScale(6, 1, ignoreTrailingZeros: true)
            .WithMessage("At most one decimal place.");
        RuleFor(i => i.StoryPoints).InclusiveBetween(0, 1_000);
    }
}
