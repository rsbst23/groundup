using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Scopes;

/// <summary>GU-92: <see cref="ScopePeopleService"/> lets in whoever may enter the scope, and only them.</summary>
public sealed class ScopePeopleServiceTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CallerId = Guid.NewGuid();
    private static readonly Guid OtherId = Guid.NewGuid();

    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly ScopePeopleService _sut;

    public ScopePeopleServiceTests()
    {
        _currentUser.UserId.Returns(CallerId);
        _permissions.GetEffectivePermissionsAsync(default, default, default).ReturnsForAnyArgs(NoGrants());
        _memberships.GetAsync(default, default, default).ReturnsForAnyArgs(OperationResult<MembershipDto>.NotFound());
        _memberships.ListPeopleAtAsync(default, default!, default, default).ReturnsForAnyArgs(
            OperationResult<PaginatedData<ScopePersonDto>>.Ok(Page(new ScopePersonDto(OtherId, "Bob"))));
        _sut = new ScopePeopleService(_currentUser, ScopeStubs.Chains(), ScopeStubs.Registry(), _memberships, _permissions);
    }

    private static PaginatedData<ScopePersonDto> Page(params ScopePersonDto[] people)
        => new() { Items = people.ToList(), PageNumber = 1, PageSize = 10, TotalRecords = people.Length };

    private static EffectivePermissionsReport NoGrants()
        => new(false, null, [], new EffectivePermissions(false, new HashSet<string>(), new HashSet<string>(), new HashSet<Guid>(), []));

    private void GivenMember()
        => _memberships.GetAsync(CallerId, PermissionServiceKit.Tenant(TenantId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<MembershipDto>.Ok(
                new MembershipDto(Guid.NewGuid(), CallerId, PermissionServiceKit.TenantLevelId, TenantId, null, null, MembershipStatus.Active)));

    [Fact]
    public async Task ListAsync_NotSignedIn_Unauthorized_AndNothingIsRead()
    {
        _currentUser.UserId.Returns(Guid.Empty);

        var result = await _sut.ListAsync(PermissionServiceKit.Tenant(TenantId), new FilterParams());

        result.StatusCode.Should().Be(401);
        await _memberships.DidNotReceiveWithAnyArgs().ListPeopleAtAsync(default, default!, default, default);
    }

    [Fact]
    public async Task ListAsync_SomeoneWhoMayNotEnter_TheSameNotFoundAsAMissingScope()
    {
        var result = await _sut.ListAsync(PermissionServiceKit.Tenant(TenantId), new FilterParams());

        result.StatusCode.Should().Be(404);
        result.ErrorCode.Should().Be(AuthErrorCodes.ScopeNotFound);
        await _memberships.DidNotReceiveWithAnyArgs().ListPeopleAtAsync(default, default!, default, default);
    }

    [Fact]
    public async Task ListAsync_AMember_GetsThePeopleWithTheirFilter()
    {
        GivenMember();
        var filter = new FilterParams { SearchTerm = "bo", PageSize = 5 };

        var result = await _sut.ListAsync(PermissionServiceKit.Tenant(TenantId), filter);

        result.Success.Should().BeTrue();
        result.Data!.Items.Should().ContainSingle(p => p.DisplayName == "Bob");
        await _memberships.Received(1).ListPeopleAtAsync(PermissionServiceKit.Tenant(TenantId), filter, null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task FindAsync_AsksForThatOnePerson_AndAnswersNullWhenTheyAreNotThere()
    {
        GivenMember();

        var found = await _sut.FindAsync(PermissionServiceKit.Tenant(TenantId), OtherId);
        _memberships.ListPeopleAtAsync(default, default!, default, default).ReturnsForAnyArgs(
            OperationResult<PaginatedData<ScopePersonDto>>.Ok(Page()));
        var missing = await _sut.FindAsync(PermissionServiceKit.Tenant(TenantId), Guid.NewGuid());

        found.Data!.UserId.Should().Be(OtherId);
        missing.Success.Should().BeTrue();
        missing.Data.Should().BeNull();
        await _memberships.Received().ListPeopleAtAsync(PermissionServiceKit.Tenant(TenantId), Arg.Any<FilterParams>(), OtherId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAsync_ByLevelKey_AnUnknownLevel_NotFound_AndAKnownOneLists()
    {
        GivenMember();

        var unknown = await _sut.ListAsync("nope", TenantId, new FilterParams());
        var known = await _sut.ListAsync(GroundUp.Core.Scopes.ScopeLevelKeys.Tenant, TenantId, new FilterParams());

        unknown.StatusCode.Should().Be(404);
        known.Success.Should().BeTrue();
    }

    [Fact]
    public async Task FindAsync_SomeoneWhoMayNotEnter_NotFound()
    {
        var result = await _sut.FindAsync(PermissionServiceKit.Tenant(TenantId), OtherId);

        result.StatusCode.Should().Be(404);
    }
}
