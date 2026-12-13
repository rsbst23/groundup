using FluentValidation;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Api.Validators;

/// <summary>A todo item to create or update (GU-92); the lengths are the columns'.</summary>
public sealed class TodoItemDtoValidator : AbstractValidator<TodoItemDto>
{
    public TodoItemDtoValidator()
    {
        RuleFor(t => t.Title).NotEmpty().MaximumLength(200);
        RuleFor(t => t.Description).MaximumLength(1000);
    }
}