using FluentValidation;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Api.Validators;

/// <summary>A workspace to create or update (GU-92); the lengths are the columns'.</summary>
public sealed class WorkspaceDtoValidator : AbstractValidator<WorkspaceDto>
{
    public WorkspaceDtoValidator()
    {
        RuleFor(w => w.Name).NotEmpty().MaximumLength(200);
        RuleFor(w => w.Description).MaximumLength(1000);
    }
}