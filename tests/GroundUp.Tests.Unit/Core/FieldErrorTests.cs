using FluentAssertions;
using GroundUp.Core;
using GroundUp.Core.Results;

namespace GroundUp.Tests.Unit.Core;

/// <summary>Field errors on <see cref="OperationResult{T}"/> and <see cref="OperationResult"/> (GU-92).</summary>
public sealed class FieldErrorTests
{
    private static readonly FieldError[] TwoErrors =
    [
        new("email", "'Email' is not a valid email address.", "EmailValidator"),
        new("options[0].value", "'Value' must not be empty.", "NotEmptyValidator"),
    ];

    [Fact]
    public void ValidationFailed_FieldErrors_BadRequestWithMessagesAndFields()
    {
        var result = OperationResult<string>.ValidationFailed(TwoErrors);

        result.Success.Should().BeFalse();
        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Message.Should().Be("Validation failed");
        result.Errors.Should().Equal(TwoErrors.Select(e => e.Message));
        result.FieldErrors.Should().Equal(TwoErrors);
    }

    [Fact]
    public void ValidationFailed_Message_UsesIt()
    {
        OperationResult<string>.ValidationFailed(TwoErrors, "Check the form").Message.Should().Be("Check the form");
        OperationResult.ValidationFailed(TwoErrors, "Check the form").Message.Should().Be("Check the form");
    }

    [Fact]
    public void ValidationFailed_NonGeneric_SameShape()
    {
        var result = OperationResult.ValidationFailed(TwoErrors);

        result.Success.Should().BeFalse();
        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Errors.Should().Equal(TwoErrors.Select(e => e.Message));
        result.FieldErrors.Should().Equal(TwoErrors);
    }

    [Fact]
    public void FieldFailure_Defaults_400WithOneFieldError()
    {
        var result = OperationResult<Guid>.FieldFailure("customerId", "The customer is not in this organization.", "CustomerNotFound");

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        result.Message.Should().Be("The customer is not in this organization.");
        result.Errors.Should().Equal("The customer is not in this organization.");
        result.FieldErrors.Should().Equal(new FieldError("customerId", "The customer is not in this organization.", "CustomerNotFound"));
    }

    [Fact]
    public void FieldFailure_StatusAndErrorCode_UsesThem()
    {
        var result = OperationResult.FieldFailure("name", "Taken", statusCode: 409, errorCode: ErrorCodes.Conflict);

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(ErrorCodes.Conflict);
        result.FieldErrors.Should().ContainSingle().Which.Code.Should().BeNull();
    }

    [Fact]
    public void AsFailure_GenericToGeneric_KeepsEverything()
    {
        var failure = OperationResult<string>.ValidationFailed(TwoErrors, "Check the form");

        var converted = failure.AsFailure<int>();

        converted.Should().BeEquivalentTo(failure, o => o.Excluding(r => r.Data));
        converted.Data.Should().Be(0);
    }

    [Fact]
    public void AsFailure_GenericToNonGenericAndBack_KeepsEverything()
    {
        var failure = OperationResult<string>.Fail("Gone", 404, ErrorCodes.NotFound, ["one", "two"]);

        var nonGeneric = failure.AsFailure();
        var back = nonGeneric.AsFailure<string>();

        nonGeneric.Should().BeEquivalentTo(new { Success = false, Message = "Gone", StatusCode = 404, ErrorCode = ErrorCodes.NotFound, Errors = new[] { "one", "two" }, FieldErrors = (FieldError[]?)null });
        back.Should().BeEquivalentTo(failure);
    }

    [Fact]
    public void AsFailure_NonGenericWithFieldErrors_KeepsThem()
    {
        OperationResult.ValidationFailed(TwoErrors).AsFailure<string>().FieldErrors.Should().Equal(TwoErrors);
    }

    [Fact]
    public void AsFailure_OnSuccess_Throws()
    {
        var generic = () => OperationResult<string>.Ok("x").AsFailure<int>();
        var toNonGeneric = () => OperationResult<string>.Ok("x").AsFailure();
        var nonGeneric = () => OperationResult.Ok().AsFailure<int>();

        generic.Should().Throw<InvalidOperationException>();
        toNonGeneric.Should().Throw<InvalidOperationException>();
        nonGeneric.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void Fail_ExistingFactories_NoFieldErrors()
    {
        OperationResult<string>.BadRequest("Bad", ["x"]).FieldErrors.Should().BeNull();
        OperationResult.NotFound().FieldErrors.Should().BeNull();
    }
}
