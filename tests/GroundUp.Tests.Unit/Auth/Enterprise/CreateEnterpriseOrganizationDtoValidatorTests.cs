using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Validators;

namespace GroundUp.Tests.Unit.Auth.Enterprise;

/// <summary>GU-69 Requirement 3.3 and G3: the request's name, slug (a host label) and email.</summary>
public sealed class CreateEnterpriseOrganizationDtoValidatorTests
{
    private readonly CreateEnterpriseOrganizationDtoValidator _sut = new();

    [Fact]
    public void Validate_AValidRequest_Passes()
        => _sut.Validate(new CreateEnterpriseOrganizationDto(" Acme ", "acme-west", "admin@acme.example")).IsValid.Should().BeTrue();

    [Theory]
    [InlineData(null, "acme", "a@b.example", "Name")]
    [InlineData(" ", "acme", "a@b.example", "Name")]
    [InlineData("Acme", null, "a@b.example", "Slug")]
    [InlineData("Acme", "Acme", "a@b.example", "Slug")]
    [InlineData("Acme", "-acme", "a@b.example", "Slug")]
    [InlineData("Acme", "acme-", "a@b.example", "Slug")]
    [InlineData("Acme", "ac--me", "a@b.example", "Slug")]
    [InlineData("Acme", "acme.west", "a@b.example", "Slug")]
    [InlineData("Acme", "acme", null, "FirstAdminEmail")]
    [InlineData("Acme", "acme", "not-an-email", "FirstAdminEmail")]
    public void Validate_AnInvalidField_NamesIt(string? name, string? slug, string? email, string field)
    {
        var result = _sut.Validate(new CreateEnterpriseOrganizationDto(name, slug, email));

        result.IsValid.Should().BeFalse();
        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be(field);
    }

    [Fact]
    public void Validate_ASlugOf64Characters_IsTooLongForAHost()
    {
        _sut.Validate(new CreateEnterpriseOrganizationDto("Acme", new string('a', 63), "a@b.example")).IsValid.Should().BeTrue();

        var result = _sut.Validate(new CreateEnterpriseOrganizationDto("Acme", new string('a', 64), "a@b.example"));

        result.Errors.Should().ContainSingle().Which.ErrorMessage.Should().Contain("63");
    }

    [Fact]
    public void Validate_ANameOf201Characters_IsTooLong()
        => _sut.Validate(new CreateEnterpriseOrganizationDto(new string('n', 201), "acme", "a@b.example"))
            .Errors.Should().ContainSingle().Which.PropertyName.Should().Be("Name");
}
