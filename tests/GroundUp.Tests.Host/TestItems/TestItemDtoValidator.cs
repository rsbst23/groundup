using FluentValidation;

namespace GroundUp.Tests.Host.TestItems;

/// <summary>A few rules, so validation and field errors can be tested over HTTP.</summary>
public sealed class TestItemDtoValidator : AbstractValidator<TestItemDto>
{
    public TestItemDtoValidator()
    {
        RuleFor(t => t.Name).NotEmpty().MaximumLength(200);
        RuleFor(t => t.Code).MaximumLength(50);
        RuleFor(t => t.Count).GreaterThanOrEqualTo(0);
        RuleFor(t => t.Discount).InclusiveBetween(0, 100);
        RuleFor(t => t.Kind).IsEnumName(typeof(TestItemKind), caseSensitive: false);
    }
}