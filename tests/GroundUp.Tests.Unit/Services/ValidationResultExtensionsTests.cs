using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using GroundUp.Core;
using GroundUp.Core.Results;
using GroundUp.Services.Validation;

namespace GroundUp.Tests.Unit.Services;

/// <summary>FluentValidation results to field errors (GU-92).</summary>
public sealed class ValidationResultExtensionsTests
{
    private sealed record Option(string Value);

    private sealed record Request(string Name, string Email, List<Option> Options, DateTime? Start, DateTime? End);

    private sealed class RequestValidator : AbstractValidator<Request>
    {
        public RequestValidator()
        {
            RuleFor(r => r.Name).NotEmpty();
            RuleFor(r => r.Email).EmailAddress().WithErrorCode("EmailInvalid");
            RuleForEach(r => r.Options).ChildRules(o => o.RuleFor(x => x.Value).NotEmpty());
            RuleFor(r => r).Must(r => r.Start is null || r.End is null || r.Start <= r.End).WithMessage("Start must be before end.");
        }
    }

    private static ValidationResult Validate(Request request) => new RequestValidator().Validate(request);

    private static Request Bad() => new("", "nope", [new("a"), new("")], new DateTime(2026, 2, 1), new DateTime(2026, 1, 1));

    [Fact]
    public void ToFieldErrors_Failures_FieldPathsAndCodes()
    {
        var errors = Validate(Bad()).ToFieldErrors();

        errors.Select(e => (e.Field, e.Code)).Should().Equal(
            ("name", "NotEmptyValidator"),
            ("email", "EmailInvalid"),
            ("options[1].value", "NotEmptyValidator"),
            ("", "PredicateValidator"));
        errors[3].Message.Should().Be("Start must be before end.");
    }

    [Fact]
    public void ToFieldErrors_Valid_Empty()
    {
        Validate(new Request("A", "a@example.com", [], null, null)).ToFieldErrors().Should().BeEmpty();
    }

    [Fact]
    public void ToFieldErrors_NoErrorCode_NullCode()
    {
        var result = new ValidationResult([new ValidationFailure("Name", "Required") { ErrorCode = "" }]);

        result.ToFieldErrors().Should().Equal(new FieldError("name", "Required", null));
    }

    [Theory]
    [InlineData("Email", "email")]
    [InlineData("Customer.Email", "customer.email")]
    [InlineData("Options[0].Value", "options[0].value")]
    [InlineData("already.camel", "already.camel")]
    [InlineData("ID", "id")]
    [InlineData("URLValue", "urlValue")]
    [InlineData("Items[12].ProductID", "items[12].productID")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void ToFieldPath_PropertyName_CamelCasePerSegment(string? propertyName, string expected)
    {
        ValidationResultExtensions.ToFieldPath(propertyName).Should().Be(expected);
    }

    [Fact]
    public void ToFailure_Generic_ValidationFailedWithFieldErrors()
    {
        var validation = Validate(Bad());

        var result = validation.ToFailure<Guid>();

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Message.Should().Be(ValidationResultExtensions.DefaultMessage);
        result.Errors.Should().Equal(validation.Errors.Select(e => e.ErrorMessage));
        result.FieldErrors.Should().HaveCount(4);
    }

    [Fact]
    public void ToFailure_Message_KeepsTheCallersMessage()
    {
        var validation = Validate(Bad());

        validation.ToFailure<Guid>(validation.Errors[0].ErrorMessage).Message.Should().Be("'Name' must not be empty.");
        validation.ToFailure("Check the form").Message.Should().Be("Check the form");
    }

    [Fact]
    public void ToFailure_NonGeneric_SameFieldErrors()
    {
        var validation = Validate(Bad());

        validation.ToFailure().FieldErrors.Should().Equal(validation.ToFieldErrors());
    }
}
