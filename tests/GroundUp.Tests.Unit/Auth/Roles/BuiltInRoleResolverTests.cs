using FluentAssertions;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Results;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Roles;

public sealed class BuiltInRoleResolverTests
{
    [Fact]
    public async Task FindRoleIdAsync_AskstheRepositoryForTheSystemRoleOfThatName()
    {
        var id = Guid.NewGuid();
        var roles = Substitute.For<IRoleRepository>();
        roles.FindSystemRoleIdAsync("Project Viewer", Arg.Any<CancellationToken>()).Returns(OperationResult<Guid>.Ok(id));

        var result = await new BuiltInRoleResolver(roles).FindRoleIdAsync("Project Viewer");

        result.Success.Should().BeTrue();
        result.Data.Should().Be(id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task FindRoleIdAsync_ABlankName_NotFound_WithoutAskingTheRepository(string name)
    {
        var roles = Substitute.For<IRoleRepository>();

        var result = await new BuiltInRoleResolver(roles).FindRoleIdAsync(name);

        result.StatusCode.Should().Be(404);
        await roles.DidNotReceive().FindSystemRoleIdAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
