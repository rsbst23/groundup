using FluentAssertions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Scopes;
using ProjectTracker.Api.Services;
using ProjectTracker.Api.Validators;
using FluentValidation;

namespace ProjectTracker.Tests.Unit.Services;

/// <summary>
/// <see cref="ProjectService"/> (GU-113): the order of its steps and what it undoes. Who may do what is
/// covered against real permissions in the integration tests; here the collaborators are substitutes.
/// </summary>
public sealed class ProjectServiceTests
{
    private static readonly ScopeLevelDto TenantLevel = new(Guid.NewGuid(), "tenant", "Tenant", null, null, true, true, 1);
    private static readonly ScopeLevelDto ProjectLevel = new(Guid.NewGuid(), ProjectScopeHierarchy.Key, "Project", null, TenantLevel.Id, false, false, 2);

    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _userId = Guid.NewGuid();
    private readonly IBaseRepository<ProjectDto> _repository = Substitute.For<IBaseRepository<ProjectDto>>();
    private readonly IScopeLifecycleService _lifecycle = Substitute.For<IScopeLifecycleService>();
    private readonly IScopeDirectoryService _directory = Substitute.For<IScopeDirectoryService>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();

    private ProjectService CreateSut()
    {
        var currentUser = Substitute.For<ICurrentUser>();
        currentUser.UserId.Returns(_userId);
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(_tenantId);
        var levels = Substitute.For<IScopeLevelRegistry>();
        levels.GetAsync(ScopeLevelKeys.Tenant, Arg.Any<CancellationToken>()).Returns(TenantLevel);
        levels.GetAsync(ProjectScopeHierarchy.Key, Arg.Any<CancellationToken>()).Returns(ProjectLevel);
        var services = new ServiceCollection();
        services.AddSingleton<IValidator<ProjectDto>, ProjectDtoValidator>();
        _lifecycle.CanCreateUnderAsync(Arg.Any<ScopeRef>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _lifecycle.OnScopeCreatedAsync(Arg.Any<ScopeRef>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _repository.GetAllAsync(Arg.Any<FilterParams>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<ProjectDto>>.Ok(new PaginatedData<ProjectDto> { Items = [], PageNumber = 1, PageSize = 1, TotalRecords = 0 }));
        _repository.AddAsync(Arg.Any<ProjectDto>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<ProjectDto>.Ok(call.Arg<ProjectDto>(), statusCode: 201));
        return new ProjectService(
            _repository, Substitute.For<IEventBus>(), services.BuildServiceProvider(), _lifecycle, _directory, _permissions,
            currentUser, tenantContext, levels, Substitute.For<ISettingsService>());
    }

    private void GivenCreateAllowed(bool allowed)
        => _permissions.HasPermissionAtScopeAsync(_userId, ProjectPermissionKeys.Create, Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>()).Returns(allowed);

    [Fact]
    public async Task AddAsync_WithoutTheCreateKey_IsRefusedNamingIt_AndSavesNothing()
    {
        GivenCreateAllowed(false);

        var result = await CreateSut().AddAsync(new ProjectDto { Name = "Web" });

        result.Success.Should().BeFalse();
        result.StatusCode.Should().Be(403);
        result.ErrorCode.Should().Be("PERMISSION_REQUIRED");
        result.Errors.Should().Equal(ProjectPermissionKeys.Create);
        await _repository.DidNotReceive().AddAsync(Arg.Any<ProjectDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddAsync_ByNobodyWhoMayCreateUnderTheOrganization_IsRefusedBeforeTheKeyIsChecked()
    {
        var sut = CreateSut();
        _lifecycle.CanCreateUnderAsync(Arg.Any<ScopeRef>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("Not a member.", 403));

        var result = await sut.AddAsync(new ProjectDto { Name = "Web" });

        result.StatusCode.Should().Be(403);
        await _permissions.DidNotReceive().HasPermissionAtScopeAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().AddAsync(Arg.Any<ProjectDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddAsync_WhenTheAccessStepFails_DeletesTheSavedProject()
    {
        GivenCreateAllowed(true);
        var sut = CreateSut();
        _lifecycle.OnScopeCreatedAsync(Arg.Any<ScopeRef>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("No Admin role.", 500));
        _repository.DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());

        var result = await sut.AddAsync(new ProjectDto { Id = Guid.NewGuid(), Name = "Web" });

        result.Success.Should().BeFalse();
        await _repository.Received(1).DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddAsync_StoresTheKeyInCapitals_AndAlwaysCreatesPrivate()
    {
        GivenCreateAllowed(true);

        var result = await CreateSut().AddAsync(new ProjectDto { Name = "Web", Key = "web", AccessLevel = ProjectTracker.Api.Entities.ProjectAccessLevel.Open });

        result.Success.Should().BeTrue();
        result.Data!.Key.Should().Be("WEB");
        result.Data.AccessLevel.Should().Be(ProjectTracker.Api.Entities.ProjectAccessLevel.Private);
    }

    [Fact]
    public async Task AddAsync_ANameAnotherProjectHasIgnoringCase_IsRefusedWithTheNameField()
    {
        GivenCreateAllowed(true);
        var sut = CreateSut();
        _repository.GetAllAsync(Arg.Any<FilterParams>(), Arg.Any<CancellationToken>()).Returns(
            OperationResult<PaginatedData<ProjectDto>>.Ok(new PaginatedData<ProjectDto>
            {
                Items = [new ProjectDto { Id = Guid.NewGuid(), Name = "WEB STORE", Key = "WS" }],
                PageNumber = 1,
                PageSize = 100,
                TotalRecords = 1
            }));

        var result = await sut.AddAsync(new ProjectDto { Name = "web store", Key = "WS2" });

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(ProjectTrackerErrorCodes.NameTaken);
        result.FieldErrors.Should().Contain(f => f.Field == "name");
        await _repository.DidNotReceive().AddAsync(Arg.Any<ProjectDto>(), Arg.Any<CancellationToken>());
    }
}
