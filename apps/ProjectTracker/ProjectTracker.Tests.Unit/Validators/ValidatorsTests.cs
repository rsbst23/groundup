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

    // Issues (R1.3)

    private static IssueDto Issue() => new() { Title = "Fix the login", Type = IssueType.Bug, Status = IssueStatus.ToDo, Priority = IssuePriority.High };

    [Fact]
    public void Issue_Valid_NoErrors()
    {
        var issue = Issue();
        issue.Title = new string('t', 255);
        issue.Description = new string('d', 10_000);
        issue.EstimateHours = 10_000m;
        issue.StoryPoints = 1_000;
        Errors(new IssueDtoValidator(), issue).Should().BeEmpty();
    }

    [Fact]
    public void Issue_NoTitle_NotEmpty()
    {
        var issue = Issue();
        issue.Title = "";
        ShouldFail(new IssueDtoValidator(), issue, "title", "NotEmptyValidator");
    }

    [Fact]
    public void Issue_LongTitle_MaximumLength()
    {
        var issue = Issue();
        issue.Title = new string('t', 256);
        ShouldFail(new IssueDtoValidator(), issue, "title", "MaximumLengthValidator");
    }

    [Fact]
    public void Issue_LongDescription_MaximumLength()
    {
        var issue = Issue();
        issue.Description = new string('d', 10_001);
        ShouldFail(new IssueDtoValidator(), issue, "description", "MaximumLengthValidator");
    }

    [Fact]
    public void Issue_UnknownPriority_IsInEnum()
    {
        var issue = Issue();
        issue.Priority = (IssuePriority)9;
        ShouldFail(new IssueDtoValidator(), issue, "priority", "EnumValidator");
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(10_000.1)]
    public void Issue_EstimateOutOfRange_InclusiveBetween(double hours)
    {
        var issue = Issue();
        issue.EstimateHours = (decimal)hours;
        ShouldFail(new IssueDtoValidator(), issue, "estimateHours", "InclusiveBetweenValidator");
    }

    [Fact]
    public void Issue_EstimateWithTwoDecimals_PrecisionScale()
    {
        var issue = Issue();
        issue.EstimateHours = 1.25m;
        ShouldFail(new IssueDtoValidator(), issue, "estimateHours", "ScalePrecisionValidator");
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1_001)]
    public void Issue_StoryPointsOutOfRange_InclusiveBetween(int points)
    {
        var issue = Issue();
        issue.StoryPoints = points;
        ShouldFail(new IssueDtoValidator(), issue, "storyPoints", "InclusiveBetweenValidator");
    }
}
