using FluentValidation;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;

namespace ProjectTracker.Api.Validators;

/// <summary>A workspace to create or update (GU-92); the lengths are the columns'.</summary>
public sealed class WorkspaceDtoValidator : AbstractValidator<WorkspaceDto>
{
    public WorkspaceDtoValidator()
    {
        RuleFor(w => w.Name).NotEmpty().MaximumLength(200);
        RuleFor(w => w.Description).MaximumLength(1000);
        RuleFor(w => w.Key)
            .Matches(WorkspaceKeys.Pattern)
            .When(w => !string.IsNullOrEmpty(w.Key))
            .WithMessage("2 to 10 characters, A to Z and 0 to 9, starting with a letter");
    }
}