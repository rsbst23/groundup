using FluentAssertions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Repositories;
using ProjectTracker.Api.Scopes;
using ProjectTracker.Api.Services;

namespace ProjectTracker.Tests.Unit.Services;

/// <summary>
/// <see cref="ProjectStarService"/> (GU-122): only the caller's own stars, the read check, the limit and the idempotent
/// star and unstar. The database (the unique index, the cascade) is the integration tests'.
/// </summary>
public sealed class ProjectStarServiceTests
{
    private static readonly ScopeLevelDto TenantLevel = new(Guid.NewGuid(), "tenant", "Tenant", null, null, true, true, 1);
    private static readonly ScopeLevelDto ProjectLevel = new(Guid.NewGuid(), ProjectScopeHierarchy.Key, "Project", null, TenantLevel.Id, false, false, 2);
    private static readonly DateTimeOffset Now = new(2026, 12, 24, 15, 0, 0, TimeSpan.Zero);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly IProjectStarRepository _stars = Substitute.For<IProjectStarRepository>();
    private readonly IProjectRepository _projects = Substitute.For<IProjectRepository>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();

    public ProjectStarServiceTests()
    {
        _currentUser.UserId.Returns(_userId);
        _projects.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<ProjectDto>.NotFound());
        _projects.GetByIdAsync(_projectId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<ProjectDto>.Ok(new ProjectDto { Id = _projectId, Name = "Website", Key = "WEB" }));
        _stars.FindAsync(_userId, _projectId, Arg.Any<CancellationToken>()).Returns(OperationResult<StarredProjectDto?>.Ok(null));
        _stars.CountAsync(_userId, Arg.Any<CancellationToken>()).Returns(OperationResult<int>.Ok(0));
        _stars.AddAsync(_userId, _projectId, Arg.Any<DateTime>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<StarredProjectDto>.Ok(new StarredProjectDto { ProjectId = _projectId, StarredAt = call.Arg<DateTime>() }));
        _stars.RemoveAsync(_userId, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
    }

    private ProjectStarService CreateSut()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(Guid.NewGuid());
        var levels = Substitute.For<IScopeLevelRegistry>();
        levels.GetAsync(ScopeLevelKeys.Tenant, Arg.Any<CancellationToken>()).Returns(TenantLevel);
        levels.GetAsync(ProjectScopeHierarchy.Key, Arg.Any<CancellationToken>()).Returns(ProjectLevel);
        return new ProjectStarService(
            _stars, _projects, new ProjectAccess(_permissions, _currentUser, tenantContext, levels), _currentUser,
            new FixedClock(Now), Substitute.For<IEventBus>(), new ServiceCollection().BuildServiceProvider());
    }

    private void GivenRead(Guid projectId)
        => _permissions.HasPermissionAtScopeAsync(_userId, ProjectPermissionKeys.ProjectsRead, new ScopeRef(ProjectLevel.Id, projectId), Arg.Any<CancellationToken>()).Returns(true);

    private int ReadChecks() => _permissions.ReceivedCalls()
        .Count(c => c.GetMethodInfo().Name == nameof(IPermissionService.HasPermissionAtScopeAsync)
            && (string)c.GetArguments()[1]! == ProjectPermissionKeys.ProjectsRead);

    // ── star ──────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task StarAsync_AProjectTheCallerMayRead_IsStarredNow_WithItsKeyAndName()
    {
        GivenRead(_projectId);

        var result = await CreateSut().StarAsync(_projectId);

        result.StatusCode.Should().Be(200);
        result.Data.Should().BeEquivalentTo(new StarredProjectDto { ProjectId = _projectId, Key = "WEB", Name = "Website", StarredAt = Now.UtcDateTime });
        await _stars.Received(1).AddAsync(_userId, _projectId, Now.UtcDateTime, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StarAsync_AlreadyStarred_ReturnsTheStar_AndAddsNothing()
    {
        GivenRead(_projectId);
        var earlier = Now.UtcDateTime.AddDays(-3);
        _stars.FindAsync(_userId, _projectId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<StarredProjectDto?>.Ok(new StarredProjectDto { ProjectId = _projectId, StarredAt = earlier }));

        var result = await CreateSut().StarAsync(_projectId);

        result.StatusCode.Should().Be(200);
        result.Data!.StarredAt.Should().Be(earlier, "the first star's time stays");
        await _stars.DidNotReceive().AddAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StarAsync_AProjectTheCallerMayNotRead_Is404_AndAddsNothing()
    {
        var result = await CreateSut().StarAsync(_projectId);

        result.StatusCode.Should().Be(404);
        await _stars.DidNotReceive().AddAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StarAsync_AProjectThatDoesNotExist_Is404_BeforeAnyCheck()
    {
        var result = await CreateSut().StarAsync(Guid.NewGuid());

        result.StatusCode.Should().Be(404);
        ReadChecks().Should().Be(0);
        await _stars.DidNotReceive().AddAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData(ProjectStar.MaxPerPerson)]
    [InlineData(ProjectStar.MaxPerPerson + 5)]
    public async Task StarAsync_AtTheLimit_Is400StarLimitReached_AndAddsNothing(int count)
    {
        GivenRead(_projectId);
        _stars.CountAsync(_userId, Arg.Any<CancellationToken>()).Returns(OperationResult<int>.Ok(count));

        var result = await CreateSut().StarAsync(_projectId);

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(ProjectTrackerErrorCodes.StarLimitReached);
        result.FieldErrors.Should().ContainSingle(e => e.Field == "projectId");
        result.Message.Should().Be("You can star up to 100 projects. Remove a star first.");
        await _stars.DidNotReceive().AddAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<DateTime>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StarAsync_OneBelowTheLimit_IsStarred()
    {
        GivenRead(_projectId);
        _stars.CountAsync(_userId, Arg.Any<CancellationToken>()).Returns(OperationResult<int>.Ok(ProjectStar.MaxPerPerson - 1));

        (await CreateSut().StarAsync(_projectId)).StatusCode.Should().Be(200);
    }

    [Fact]
    public async Task StarAsync_AlreadyStarredAtTheLimit_IsStillTheStar()
    {
        GivenRead(_projectId);
        _stars.FindAsync(_userId, _projectId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<StarredProjectDto?>.Ok(new StarredProjectDto { ProjectId = _projectId, StarredAt = Now.UtcDateTime }));
        _stars.CountAsync(_userId, Arg.Any<CancellationToken>()).Returns(OperationResult<int>.Ok(ProjectStar.MaxPerPerson));

        (await CreateSut().StarAsync(_projectId)).StatusCode.Should().Be(200);
    }

    // ── list ──────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task ListAsync_LeavesOutTheProjectsTheCallerMayNoLongerRead_CheckingEachOnce_InTheStoredOrder()
    {
        var readable1 = Guid.NewGuid();
        var hidden = Guid.NewGuid();
        var readable2 = Guid.NewGuid();
        GivenRead(readable1);
        GivenRead(readable2);
        _stars.ListAsync(_userId, Arg.Any<CancellationToken>()).Returns(OperationResult<IReadOnlyList<StarredProjectDto>>.Ok(new[]
        {
            new StarredProjectDto { ProjectId = readable1, Name = "A" },
            new StarredProjectDto { ProjectId = hidden, Name = "B" },
            new StarredProjectDto { ProjectId = readable2, Name = "C" },
        }));

        var result = await CreateSut().ListAsync();

        result.Data!.Select(s => s.ProjectId).Should().Equal(readable1, readable2);
        ReadChecks().Should().Be(3);
    }

    // ── unstar ────────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task UnstarAsync_RemovesTheCallersOwnStar_WithoutAReadCheck()
    {
        var result = await CreateSut().UnstarAsync(_projectId);

        result.Success.Should().BeTrue();
        await _stars.Received(1).RemoveAsync(_userId, _projectId, Arg.Any<CancellationToken>());
        ReadChecks().Should().Be(0);
    }

    // ── no person ─────────────────────────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task EveryCall_WithNoPerson_Is401_AndTouchesNoStar()
    {
        _currentUser.UserId.Returns(Guid.Empty);
        var sut = CreateSut();

        (await sut.ListAsync()).StatusCode.Should().Be(401);
        (await sut.StarAsync(_projectId)).StatusCode.Should().Be(401);
        (await sut.UnstarAsync(_projectId)).StatusCode.Should().Be(401);
        _stars.ReceivedCalls().Should().BeEmpty();
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
