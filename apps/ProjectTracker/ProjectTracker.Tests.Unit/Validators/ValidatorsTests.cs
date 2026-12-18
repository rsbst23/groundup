using FluentAssertions;
using FluentValidation;
using GroundUp.Core.Results;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Validators;
using GroundUp.Services.Validation;

namespace ProjectTracker.Tests.Unit.Validators;

/// <summary>Project Tracker's validators (GU-92): one test per rule, with its field and code.</summary>
public sealed class ValidatorsTests
{
    private static IReadOnlyList<FieldError> Errors<T>(AbstractValidator<T> validator, T dto) => validator.Validate(dto).ToFieldErrors();

    private static void ShouldFail<T>(AbstractValidator<T> validator, T dto, string field, string code)
        => Errors(validator, dto).Should().ContainSingle()
            .Which.Should().Match<FieldError>(e => e.Field == field && e.Code == code);

    // Projects

    [Fact]
    public void Project_Valid_NoErrors()
        => Errors(new ProjectDtoValidator(), new ProjectDto { Name = "Case A" }).Should().BeEmpty();

    [Fact]
    public void Project_NoName_NotEmpty()
        => ShouldFail(new ProjectDtoValidator(), new ProjectDto { Name = "" }, "name", "NotEmptyValidator");

    [Fact]
    public void Project_LongName_MaximumLength()
        => ShouldFail(new ProjectDtoValidator(), new ProjectDto { Name = new string('w', 201) }, "name", "MaximumLengthValidator");

    [Fact]
    public void Project_LongDescription_MaximumLength()
        => ShouldFail(new ProjectDtoValidator(), new ProjectDto { Name = "x", Description = new string('d', 1001) }, "description", "MaximumLengthValidator");
}
