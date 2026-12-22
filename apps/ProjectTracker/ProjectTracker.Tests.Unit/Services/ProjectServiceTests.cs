using FluentAssertions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Roles;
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
using GroundUp.Auth.Core.Dtos;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Repositories;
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
    private readonly IProjectRepository _repository = Substitute.For<IProjectRepository>();
    private readonly IScopeChainService _chains = Substitute.For<IScopeChainService>();
    private readonly IScopeLifecycleService _lifecycle = Substitute.For<IScopeLifecycleService>();
    private readonly IScopeDirectoryService _directory = Substitute.For<IScopeDirectoryService>();
    private readonly IScopeAccessService _access = Substitute.For<IScopeAccessService>();
    private readonly IBuiltInRoleResolver _builtInRoles = Substitute.For<IBuiltInRoleResolver>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private static readonly Guid ViewerRoleId = Guid.NewGuid();
    private static readonly Guid MemberRoleId = Guid.NewGuid();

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
        _builtInRoles.FindRoleIdAsync(ProjectTrackerBuiltInRoles.ViewerName, Arg.Any<CancellationToken>()).Returns(OperationResult<Guid>.Ok(ViewerRoleId));
        _builtInRoles.FindRoleIdAsync(ProjectTrackerBuiltInRoles.MemberName, Arg.Any<CancellationToken>()).Returns(OperationResult<Guid>.Ok(MemberRoleId));
        _access.SetImplicitRoleAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<ImplicitRoleDto?>.Ok(null));
        _lifecycle.CanCreateUnderAsync(Arg.Any<ScopeRef>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _lifecycle.OnScopeCreatedAsync(Arg.Any<ScopeRef>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _repository.GetAllAsync(Arg.Any<FilterParams>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<ProjectDto>>.Ok(new PaginatedData<ProjectDto> { Items = [], PageNumber = 1, PageSize = 1, TotalRecords = 0 }));
        _repository.KeysStartingWithAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<string>>([]));
        _repository.AddAsync(Arg.Any<ProjectDto>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<ProjectDto>.Ok(call.Arg<ProjectDto>(), statusCode: 201));
        return new ProjectService(
            _repository, Substitute.For<IEventBus>(), services.BuildServiceProvider(), _lifecycle, _chains, _directory, _access, _builtInRoles, _permissions,
            new ProjectAccess(_permissions, currentUser, tenantContext, levels), currentUser, tenantContext, levels, Substitute.For<ISettingsService>(),
            PassThroughUnitOfWork(), Substitute.For<GroundUp.Audit.Core.IAuditService>());
    }

    private void GivenCreateAllowed(bool allowed)
        => _permissions.HasPermissionAtScopeAsync(_userId, ProjectPermissionKeys.ProjectsCreate, Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>()).Returns(allowed);

    [Fact]
    public async Task AddAsync_WithoutTheCreateKey_IsRefusedNamingIt_AndSavesNothing()
    {
        GivenCreateAllowed(false);

        var result = await CreateSut().AddAsync(new ProjectDto { Name = "Web" });

        result.Success.Should().BeFalse();
        result.StatusCode.Should().Be(403);
        result.ErrorCode.Should().Be("PERMISSION_REQUIRED");
        result.Errors.Should().Equal(ProjectPermissionKeys.ProjectsCreate);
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
    public async Task AddAsync_StoresTheKeyInCapitals_AndCreatesPrivateWhenNoLevelIsGiven_WithoutSettingARole()
    {
        GivenCreateAllowed(true);
        var sut = CreateSut();
        _access.ClearReceivedCalls();

        var result = await sut.AddAsync(new ProjectDto { Name = "Web", Key = "web" });

        result.Success.Should().BeTrue();
        result.Data!.Key.Should().Be("WEB");
        result.Data.AccessLevel.Should().Be(ProjectAccessLevel.Private);
        await _access.Received(1).SetImplicitRoleAsync(ProjectScopeHierarchy.Key, Arg.Any<Guid>(), null, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(ProjectAccessLevel.Limited, true)]
    [InlineData(ProjectAccessLevel.Open, false)]
    public async Task AddAsync_LimitedOrOpen_SetsTheViewerOrMemberRoleAsTheImplicitRole(ProjectAccessLevel level, bool viewer)
    {
        GivenCreateAllowed(true);

        var result = await CreateSut().AddAsync(new ProjectDto { Name = "Web", AccessLevel = level });

        result.Success.Should().BeTrue();
        await _access.Received(1).SetImplicitRoleAsync(
            ProjectScopeHierarchy.Key, Arg.Any<Guid>(), viewer ? ViewerRoleId : MemberRoleId, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AddAsync_WhenTheImplicitRoleIsRefused_RemovesTheAccessAndTheSavedProject()
    {
        GivenCreateAllowed(true);
        var sut = CreateSut();
        _access.SetImplicitRoleAsync(Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<ImplicitRoleDto?>.Fail("No.", 403));
        _lifecycle.OnScopeDeletedAsync(Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        _repository.DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());

        var result = await sut.AddAsync(new ProjectDto { Id = Guid.NewGuid(), Name = "Web", AccessLevel = ProjectAccessLevel.Open });

        result.StatusCode.Should().Be(403);
        await _lifecycle.Received(1).OnScopeDeletedAsync(Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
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

    private static readonly Guid ProjectId = Guid.NewGuid();

    /// <summary>A unit of work that runs the operation (the transaction itself is the integration tests').</summary>
    private static ProjectTracker.Api.Data.IProjectTrackerUnitOfWork PassThroughUnitOfWork()
    {
        var unitOfWork = Substitute.For<ProjectTracker.Api.Data.IProjectTrackerUnitOfWork>();
        unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task<OperationResult<ProjectDto>>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task<OperationResult<ProjectDto>>>>()(CancellationToken.None));
        unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task<OperationResult<bool>>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task<OperationResult<bool>>>>()(CancellationToken.None));
        return unitOfWork;
    }

    private ProjectService GivenAnExistingProject(string name = "Web", string key = "WEB")
    {
        var sut = CreateSut();
        _repository.GetByIdAsync(ProjectId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<ProjectDto>.Ok(new ProjectDto { Id = ProjectId, Name = name, Key = key, AccessLevel = ProjectAccessLevel.Private }));
        _repository.UpdateAsync(ProjectId, Arg.Any<ProjectDto>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<ProjectDto>.Ok(call.Arg<ProjectDto>()));
        _permissions.HasPermissionAtScopeAsync(_userId, ProjectPermissionKeys.ProjectsUpdate, Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>()).Returns(true);
        return sut;
    }

    [Fact]
    public async Task UpdateAsync_ANewKey_IsSaved_AndTheScopeChainIsEvictedSoTheShellShowsIt()
    {
        var sut = GivenAnExistingProject();

        var result = await sut.UpdateAsync(ProjectId, new ProjectDto { Id = ProjectId, Name = "Web", Key = "shop" });

        result.Success.Should().BeTrue();
        result.Data!.Key.Should().Be("SHOP");
        _chains.Received(1).Evict(new ScopeRef(ProjectLevel.Id, ProjectId));
    }

    [Fact]
    public async Task UpdateAsync_AKeyAnotherProjectHasOrHad_IsRefusedWithTheKeyField_AndNothingIsSaved()
    {
        var sut = GivenAnExistingProject();
        _repository.KeyTakenAsync("SHOP", ProjectId, Arg.Any<CancellationToken>()).Returns(true);

        var result = await sut.UpdateAsync(ProjectId, new ProjectDto { Id = ProjectId, Name = "Web", Key = "SHOP" });

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(ProjectTrackerErrorCodes.KeyTaken);
        result.FieldErrors.Should().Contain(f => f.Field == "key");
        await _repository.DidNotReceive().UpdateAsync(Arg.Any<Guid>(), Arg.Any<ProjectDto>(), Arg.Any<CancellationToken>());
        _chains.DidNotReceive().Evict(Arg.Any<ScopeRef>());
    }

    [Fact]
    public async Task UpdateAsync_WithoutAKey_KeepsIt_AndEvictsNothingWhenNothingShownChanged()
    {
        var sut = GivenAnExistingProject();

        var result = await sut.UpdateAsync(ProjectId, new ProjectDto { Id = ProjectId, Name = "Web", Description = "New words" });

        result.Data!.Key.Should().Be("WEB");
        _chains.DidNotReceive().Evict(Arg.Any<ScopeRef>());
        await _repository.DidNotReceive().KeyTakenAsync(Arg.Any<string>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_ANewName_EvictsTheScopeChain()
    {
        var sut = GivenAnExistingProject();

        await sut.UpdateAsync(ProjectId, new ProjectDto { Id = ProjectId, Name = "Web Store" });

        _chains.Received(1).Evict(new ScopeRef(ProjectLevel.Id, ProjectId));
    }
}
