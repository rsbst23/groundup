using FluentAssertions;
using FluentValidation;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Events;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using ProjectTracker.Api.Data;
using ProjectTracker.Api.Dtos;
using ProjectTracker.Api.Entities;
using ProjectTracker.Api.Permissions;
using ProjectTracker.Api.Repositories;
using ProjectTracker.Api.Scopes;
using ProjectTracker.Api.Services;
using ProjectTracker.Api.Validators;

namespace ProjectTracker.Tests.Unit.Services;

/// <summary>
/// <see cref="IssueService"/> (GU-92): the order of its steps, what the server sets, and the refusals. Real
/// permissions and the database are covered by the integration tests; here the collaborators are substitutes.
/// </summary>
public sealed class IssueServiceTests
{
    private static readonly ScopeLevelDto TenantLevel = new(Guid.NewGuid(), "tenant", "Tenant", null, null, true, true, 1);
    private static readonly ScopeLevelDto ProjectLevel = new(Guid.NewGuid(), ProjectScopeHierarchy.Key, "Project", null, TenantLevel.Id, false, false, 2);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _projectId = Guid.NewGuid();
    private readonly Guid _assigneeId = Guid.NewGuid();
    private readonly IIssueRepository _repository = Substitute.For<IIssueRepository>();
    private readonly IProjectRepository _projects = Substitute.For<IProjectRepository>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly IScopePeopleService _people = Substitute.For<IScopePeopleService>();
    private readonly IEventBus _events = Substitute.For<IEventBus>();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly IProjectTrackerUnitOfWork _unitOfWork = Substitute.For<IProjectTrackerUnitOfWork>();
    private readonly GroundUp.Audit.Core.IAuditService _audit = Substitute.For<GroundUp.Audit.Core.IAuditService>();
    private readonly IAreaRepository _areas = Substitute.For<IAreaRepository>();

    public IssueServiceTests()
    {
        _currentUser.UserId.Returns(_userId);
        // The unit of work runs the operation (the transaction itself is the integration tests')
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task<OperationResult<IssueDto>>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task<OperationResult<IssueDto>>>>()(CancellationToken.None));
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task<OperationResult<bool>>>>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Func<CancellationToken, Task<OperationResult<bool>>>>()(CancellationToken.None));
        _currentUser.DisplayName.Returns("Rob Reporter");
        _projects.GetByIdAsync(_projectId, Arg.Any<CancellationToken>()).Returns(OperationResult<ProjectDto>.Ok(new ProjectDto { Id = _projectId, Name = "Web", Key = "WEB" }));
        _repository.AddAsync(Arg.Any<IssueDto>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<IssueDto>.Ok(call.Arg<IssueDto>(), statusCode: 201));
        _repository.UpdateAsync(Arg.Any<Guid>(), Arg.Any<IssueDto>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<IssueDto>.Ok(call.Arg<IssueDto>()));
        _repository.DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        // GU-40: everyone may see issues without an area (the area rules are the integration tests')
        _repository.PeopleWhoMayReadAsync(_projectId, Arg.Any<Guid?>(), Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<IReadOnlyList<Guid>>.Ok(call.Arg<IReadOnlyCollection<Guid>>().ToList()));
        _people.FindAsync(Arg.Any<ScopeRef>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<ScopePersonDto?>.Ok(null));
        _people.FindAsync(Arg.Any<ScopeRef>(), _assigneeId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<ScopePersonDto?>.Ok(new ScopePersonDto(_assigneeId, "Ada Assignee")));
    }

    private IssueService CreateSut()
    {
        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(Guid.NewGuid());
        var levels = Substitute.For<IScopeLevelRegistry>();
        levels.GetAsync(ScopeLevelKeys.Tenant, Arg.Any<CancellationToken>()).Returns(TenantLevel);
        levels.GetAsync(ProjectScopeHierarchy.Key, Arg.Any<CancellationToken>()).Returns(ProjectLevel);
        var services = new ServiceCollection();
        services.AddSingleton<IValidator<IssueDto>, IssueDtoValidator>();
        return new IssueService(
            _repository, _projects, _events, services.BuildServiceProvider(),
            new ProjectAccess(_permissions, _currentUser, tenantContext, levels), _people, _currentUser, _unitOfWork, _audit, _areas);
    }

    /// <summary>The caller holds these keys at the project.</summary>
    private void GivenKeys(params string[] keys)
    {
        foreach (var key in keys)
            _permissions.HasPermissionAtScopeAsync(_userId, key, new ScopeRef(ProjectLevel.Id, _projectId), Arg.Any<CancellationToken>()).Returns(true);
    }

    private IssueDto Existing(Guid? assigneeId = null) => new()
    {
        Id = Guid.NewGuid(),
        ProjectId = _projectId,
        Number = 12,
        Key = "WEB-12",
        Title = "Old title",
        Type = IssueType.Bug,
        Status = IssueStatus.InProgress,
        Priority = IssuePriority.High,
        AssigneeId = assigneeId,
        AssigneeName = assigneeId is null ? null : "Name when assigned",
        ReporterId = Guid.NewGuid(),
        ReporterName = "First reporter",
        CreatedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)
    };

    private void GivenStored(IssueDto issue)
        => _repository.FindByKeyAsync("WEB", issue.Number, Arg.Any<CancellationToken>()).Returns(OperationResult<IssueDto>.Ok(issue));

    // ── list and get ────────────────────────────────────────────────────────

    [Fact]
    public async Task ListAsync_WithoutRead_IsNotFound_AndListsNothing()
    {
        var result = await CreateSut().ListAsync(_projectId, new FilterParams());

        result.StatusCode.Should().Be(404);
        await _repository.DidNotReceive().ListAsync(Arg.Any<Guid>(), Arg.Any<FilterParams>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAsync_AProjectNotInTheOrganization_IsNotFound_BeforeAnyPermissionCheck()
    {
        var other = Guid.NewGuid();
        _projects.GetByIdAsync(other, Arg.Any<CancellationToken>()).Returns(OperationResult<ProjectDto>.NotFound());

        var result = await CreateSut().ListAsync(other, new FilterParams());

        result.StatusCode.Should().Be(404);
        await _permissions.DidNotReceive().HasPermissionAtScopeAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAsync_WithRead_ListsTheProject()
    {
        GivenKeys(ProjectPermissionKeys.IssuesRead);
        var filter = new FilterParams { SearchTerm = "WEB-3" };
        _repository.ListAsync(_projectId, filter, Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<IssueDto>>.Ok(new PaginatedData<IssueDto> { Items = [], PageNumber = 1, PageSize = 10, TotalRecords = 0 }));

        var result = await CreateSut().ListAsync(_projectId, filter);

        result.Success.Should().BeTrue();
    }

    [Fact]
    public async Task GetAsync_NotAKey_IsNotFound_WithoutLookingItUp()
    {
        var result = await CreateSut().GetAsync("not a key");

        result.StatusCode.Should().Be(404);
        await _repository.DidNotReceive().FindByKeyAsync(Arg.Any<string>(), Arg.Any<int>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_LooksUpTheKeyInUpperCase_AndChecksReadAtTheIssuesOwnProject()
    {
        GivenStored(Existing());
        GivenKeys(ProjectPermissionKeys.IssuesRead);

        var result = await CreateSut().GetAsync("web-12");

        result.Success.Should().BeTrue();
        await _permissions.Received().HasPermissionAtScopeAsync(_userId, ProjectPermissionKeys.IssuesRead, new ScopeRef(ProjectLevel.Id, _projectId), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAsync_WithoutRead_IsNotFound()
    {
        GivenStored(Existing());

        (await CreateSut().GetAsync("WEB-12")).StatusCode.Should().Be(404);
    }

    // ── the list across projects (GU-92D) ──────────────────────────────────

    private static FilterParams AssignedTo(params string[] values) => new()
    {
        MultiValueFilters = new Dictionary<string, List<string>> { ["assigneeId"] = [.. values] }
    };

    private void GivenCandidates(params Guid[] projects)
        => _repository.ProjectsWithIssuesOfAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<IReadOnlyList<Guid>>.Ok(projects));

    private void GivenRead(Guid projectId)
        => _permissions.HasPermissionAtScopeAsync(_userId, ProjectPermissionKeys.IssuesRead, new ScopeRef(ProjectLevel.Id, projectId), Arg.Any<CancellationToken>()).Returns(true);

    [Fact]
    public async Task ListAcrossAsync_ChecksEachCandidateOnly_AndListsTheReadableOnes()
    {
        var readable = Guid.NewGuid();
        var hidden = Guid.NewGuid();
        GivenCandidates(readable, hidden);
        GivenRead(readable);
        var page = new PaginatedData<IssueDto> { Items = [], PageNumber = 1, PageSize = 10, TotalRecords = 0 };
        _repository.ListAcrossAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<FilterParams>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<IssueDto>>.Ok(page));
        var filter = AssignedTo(_assigneeId.ToString());

        var result = await CreateSut().ListAcrossAsync(filter);

        result.Success.Should().BeTrue();
        await _repository.Received(1).ProjectsWithIssuesOfAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(p => p.SequenceEqual(new[] { _assigneeId })), Arg.Any<CancellationToken>());
        await _repository.Received(1).ListAcrossAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(p => p.SequenceEqual(new[] { readable })), filter, Arg.Any<CancellationToken>());
        var checkedProjects = _permissions.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IPermissionService.HasPermissionAtScopeAsync))
            .Where(c => (string)c.GetArguments()[1]! == ProjectPermissionKeys.IssuesRead)
            .Select(c => ((ScopeRef)c.GetArguments()[2]!).ScopeId)
            .ToList();
        checkedProjects.Should().BeEquivalentTo(new[] { readable, hidden });
    }

    [Fact]
    public async Task ListAcrossAsync_NoReadableCandidate_IsAnEmptyPage_WithoutAListQuery()
    {
        GivenCandidates(Guid.NewGuid());
        var filter = AssignedTo(_assigneeId.ToString()) with { PageSize = 25 };

        var result = await CreateSut().ListAcrossAsync(filter);

        result.Success.Should().BeTrue();
        result.Data!.Items.Should().BeEmpty();
        result.Data.TotalRecords.Should().Be(0);
        result.Data.PageSize.Should().Be(25);
        await _repository.DidNotReceive().ListAcrossAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<FilterParams>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAcrossAsync_ThePersonInFiltersInAnyCasing_IsRead()
    {
        GivenCandidates();
        var filter = new FilterParams { Filters = new Dictionary<string, string> { ["AssigneeID"] = _assigneeId.ToString() } };

        var result = await CreateSut().ListAcrossAsync(filter);

        result.Success.Should().BeTrue();
        await _repository.Received(1).ProjectsWithIssuesOfAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(p => p.SequenceEqual(new[] { _assigneeId })), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAcrossAsync_UnassignedWithAPerson_IsAllowed_AndTheCandidatesAreThePersons()
    {
        GivenCandidates();

        var result = await CreateSut().ListAcrossAsync(AssignedTo(_assigneeId.ToString(), ""));

        result.Success.Should().BeTrue();
        await _repository.Received(1).ProjectsWithIssuesOfAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(p => p.SequenceEqual(new[] { _assigneeId })), Arg.Any<CancellationToken>());
    }

    // GU-169: no assignee, a search text

    private void GivenMatches(params Guid[] projects)
        => _repository.ProjectsMatchingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<IReadOnlyList<Guid>>.Ok(projects));

    private void GivenEmptyAcrossPage()
        => _repository.ListAcrossAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<FilterParams>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<IssueDto>>.Ok(new PaginatedData<IssueDto> { Items = [], PageNumber = 1, PageSize = 5, TotalRecords = 0 }));

    [Fact]
    public async Task ListAcrossAsync_NoAssigneeWithText_SearchesTheMatchingProjects_AndListsTheReadableOnes()
    {
        var readable = Guid.NewGuid();
        var hidden = Guid.NewGuid();
        GivenMatches(readable, hidden);
        GivenRead(readable);
        GivenEmptyAcrossPage();
        var filter = new FilterParams { SearchTerm = "checkout", PageSize = 5 };

        var result = await CreateSut().ListAcrossAsync(filter);

        result.Success.Should().BeTrue();
        await _repository.Received(1).ProjectsMatchingAsync("checkout", Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().ProjectsWithIssuesOfAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).ListAcrossAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(p => p.SequenceEqual(new[] { readable })), filter, Arg.Any<CancellationToken>());
        var checkedProjects = _permissions.ReceivedCalls()
            .Where(c => c.GetMethodInfo().Name == nameof(IPermissionService.HasPermissionAtScopeAsync))
            .Where(c => (string)c.GetArguments()[1]! == ProjectPermissionKeys.IssuesRead)
            .Select(c => ((ScopeRef)c.GetArguments()[2]!).ScopeId)
            .ToList();
        checkedProjects.Should().BeEquivalentTo(new[] { readable, hidden }, "only the projects with a match are checked");
    }

    [Fact]
    public async Task ListAcrossAsync_NoAssigneeWithText_NothingReadable_IsAnEmptyPage_WithoutAListQuery()
    {
        GivenMatches(Guid.NewGuid());

        var result = await CreateSut().ListAcrossAsync(new FilterParams { SearchTerm = "WEB-12", PageSize = 5 });

        result.Success.Should().BeTrue();
        result.Data!.Items.Should().BeEmpty();
        result.Data.TotalRecords.Should().Be(0);
        await _repository.DidNotReceive().ListAcrossAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<FilterParams>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ListAcrossAsync_AnAssigneeWithText_StaysWithThePersonsProjects()
    {
        GivenCandidates();
        var filter = AssignedTo(_assigneeId.ToString()) with { SearchTerm = "checkout" };

        var result = await CreateSut().ListAcrossAsync(filter);

        result.Success.Should().BeTrue();
        await _repository.DidNotReceive().ProjectsMatchingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).ProjectsWithIssuesOfAsync(
            Arg.Is<IReadOnlyCollection<Guid>>(p => p.SequenceEqual(new[] { _assigneeId })), Arg.Any<CancellationToken>());
    }

    public static TheoryData<string, FilterParams> RefusedWithText => new()
    {
        { "whitespace text", new FilterParams { SearchTerm = "   " } },
        { "only Unassigned and text", AssignedTo("") with { SearchTerm = "checkout" } },
        { "an assignee that is not an id, and text", AssignedTo("me") with { SearchTerm = "checkout" } },
        { "21 values and text", AssignedTo([.. Enumerable.Range(0, 21).Select(_ => Guid.NewGuid().ToString())]) with { SearchTerm = "checkout" } },
        { "an empty assigneeId in filters, and text", new FilterParams { SearchTerm = "checkout", Filters = new Dictionary<string, string> { ["assigneeId"] = "" } } }
    };

    [Theory]
    [MemberData(nameof(RefusedWithText))]
    public async Task ListAcrossAsync_NoValidAssignee_AndNoUsableTextToSearchAll_Is400_BeforeAnyQuery(string scenario, FilterParams filter)
    {
        var result = await CreateSut().ListAcrossAsync(filter);

        result.StatusCode.Should().Be(400, scenario);
        result.ErrorCode.Should().Be(ProjectTrackerErrorCodes.AssigneeRequired);
        await _repository.DidNotReceive().ProjectsMatchingAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().ProjectsWithIssuesOfAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
    }

    public static TheoryData<string, FilterParams> RefusedAssignees => new()
    {
        { "no assignee", new FilterParams() },
        { "only Unassigned", AssignedTo("") },
        { "21 values", AssignedTo([.. Enumerable.Range(0, 21).Select(_ => Guid.NewGuid().ToString())]) },
        { "not an id", AssignedTo(Guid.NewGuid().ToString(), "me") }
    };

    [Theory]
    [MemberData(nameof(RefusedAssignees))]
    public async Task ListAcrossAsync_WithoutAValidAssignee_Is400AssigneeRequired_BeforeAnyQuery(string scenario, FilterParams filter)
    {
        var result = await CreateSut().ListAcrossAsync(filter);

        result.StatusCode.Should().Be(400, scenario);
        result.ErrorCode.Should().Be(ProjectTrackerErrorCodes.AssigneeRequired);
        result.FieldErrors.Should().ContainSingle(e => e.Field == "assigneeId");
        await _repository.DidNotReceive().ProjectsWithIssuesOfAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
        await _permissions.DidNotReceive().HasPermissionAtScopeAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<ScopeRef>(), Arg.Any<CancellationToken>());
    }

    // ── create ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task CreateAsync_WithReadButNotCreate_IsRefusedNamingTheKey_AndSavesNothing()
    {
        GivenKeys(ProjectPermissionKeys.IssuesRead);

        var result = await CreateSut().CreateAsync(_projectId, new IssueDto { Title = "New" });

        result.StatusCode.Should().Be(403);
        result.ErrorCode.Should().Be("PERMISSION_REQUIRED");
        result.Errors.Should().Equal(ProjectPermissionKeys.IssuesCreate);
        await _repository.DidNotReceive().AddAsync(Arg.Any<IssueDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_WithoutRead_IsNotFound()
    {
        (await CreateSut().CreateAsync(_projectId, new IssueDto { Title = "New" })).StatusCode.Should().Be(404);
        await _repository.DidNotReceive().AddAsync(Arg.Any<IssueDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_SetsTheDefaults_TheReporter_AndTheProject_IgnoringTheRequestsValuesForThem()
    {
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate);
        var request = new IssueDto
        {
            Title = "  Fix the login  ",
            ProjectId = Guid.NewGuid(),
            Number = 99,
            ReporterId = Guid.NewGuid(),
            ReporterName = "Someone else",
            AssigneeName = "Made up"
        };

        var result = await CreateSut().CreateAsync(_projectId, request);

        result.StatusCode.Should().Be(201);
        await _repository.Received(1).AddAsync(Arg.Is<IssueDto>(i =>
            i.Title == "Fix the login" && i.ProjectId == _projectId && i.Number == 0
            && i.Type == IssueType.Task && i.Status == IssueStatus.ToDo && i.Priority == IssuePriority.Medium
            && i.ReporterId == _userId && i.ReporterName == "Rob Reporter"
            && i.AssigneeId == null && i.AssigneeName == null), Arg.Any<CancellationToken>());
        await _events.Received(1).PublishAsync(Arg.Any<EntityCreatedEvent<IssueDto>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_ACallerWithoutADisplayName_IsReportedByTheirEmailsNamePart()
    {
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate);
        _currentUser.DisplayName.Returns((string?)null);
        _currentUser.Email.Returns("ada.lovelace@example.com");

        await CreateSut().CreateAsync(_projectId, new IssueDto { Title = "New" });

        await _repository.Received(1).AddAsync(Arg.Is<IssueDto>(i => i.ReporterName == "ada.lovelace"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_AnInvalidIssue_FailsValidation_BeforeTheAssigneeIsChecked()
    {
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate);

        var result = await CreateSut().CreateAsync(_projectId, new IssueDto { Title = "   ", AssigneeId = _assigneeId });

        result.StatusCode.Should().Be(400);
        result.FieldErrors.Should().ContainSingle(f => f.Field == "title");
        await _people.DidNotReceive().FindAsync(Arg.Any<ScopeRef>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _repository.DidNotReceive().AddAsync(Arg.Any<IssueDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_AnAssigneeWhoIsNotAMember_IsAFieldError_AndSavesNothing()
    {
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate);

        var result = await CreateSut().CreateAsync(_projectId, new IssueDto { Title = "New", AssigneeId = Guid.NewGuid() });

        result.StatusCode.Should().Be(400);
        result.FieldErrors.Should().ContainSingle(f => f.Field == "assigneeId");
        await _repository.DidNotReceive().AddAsync(Arg.Any<IssueDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_AMemberAsAssignee_StoresTheirName_LookedUpInTheProject()
    {
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate);

        await CreateSut().CreateAsync(_projectId, new IssueDto { Title = "New", AssigneeId = _assigneeId });

        await _people.Received(1).FindAsync(new ScopeRef(ProjectLevel.Id, _projectId), _assigneeId, Arg.Any<CancellationToken>());
        await _repository.Received(1).AddAsync(Arg.Is<IssueDto>(i => i.AssigneeId == _assigneeId && i.AssigneeName == "Ada Assignee"), Arg.Any<CancellationToken>());
    }

    // ── update ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task UpdateAsync_ByAViewer_IsRefusedNamingTheKey()
    {
        GivenStored(Existing());
        GivenKeys(ProjectPermissionKeys.IssuesRead);

        var result = await CreateSut().UpdateAsync("WEB-12", new IssueDto { Title = "Changed" });

        result.StatusCode.Should().Be(403);
        result.Errors.Should().Equal(ProjectPermissionKeys.IssuesUpdate);
        await _repository.DidNotReceive().UpdateAsync(Arg.Any<Guid>(), Arg.Any<IssueDto>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_KeepsWhatTheServerOwns_AndWhatWasLeftOut()
    {
        var existing = Existing();
        GivenStored(existing);
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesUpdate);

        var result = await CreateSut().UpdateAsync("WEB-12", new IssueDto
        {
            Title = "Changed",
            Status = IssueStatus.Done,
            ProjectId = Guid.NewGuid(),
            Number = 1,
            ReporterId = Guid.NewGuid(),
            ReporterName = "Not me",
            IsFlagged = true
        });

        result.Success.Should().BeTrue();
        await _repository.Received(1).UpdateAsync(existing.Id, Arg.Is<IssueDto>(i =>
            i.Title == "Changed" && i.Status == IssueStatus.Done && i.IsFlagged
            && i.Type == IssueType.Bug && i.Priority == IssuePriority.High
            && i.ProjectId == _projectId && i.Number == 12
            && i.ReporterId == existing.ReporterId && i.ReporterName == "First reporter"
            && i.CreatedAt == existing.CreatedAt), Arg.Any<CancellationToken>());
        await _events.Received(1).PublishAsync(Arg.Any<EntityUpdatedEvent<IssueDto>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_PublishesTheChangedFields_WithTheKey_InTheUnitOfWork()
    {
        // GU-125: old and new values, from the issue before and the repository's result
        var existing = Existing();
        GivenStored(existing);
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesUpdate);
        EntityUpdatedEvent<IssueDto>? published = null;
        await _events.PublishAsync(Arg.Do<EntityUpdatedEvent<IssueDto>>(e => published = e), Arg.Any<CancellationToken>());

        await CreateSut().UpdateAsync("WEB-12", new IssueDto { Title = "Old title", Type = IssueType.Bug, Status = IssueStatus.InProgress, Priority = IssuePriority.Lowest });

        published.Should().NotBeNull();
        published!.RecordLabel.Should().Be("WEB-12");
        published.Changes.Select(c => c.Field).Should().Equal("priority");
        published.Changes[0].OldValue!.Value.GetInt32().Should().Be((int)IssuePriority.High);
        published.Changes[0].NewValue!.Value.GetInt32().Should().Be((int)IssuePriority.Lowest);
        await _unitOfWork.Received(1).ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task<OperationResult<IssueDto>>>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_TheSameAssignee_IsNotCheckedAgain_AndKeepsTheirName()
    {
        var formerMember = Guid.NewGuid();
        GivenStored(Existing(formerMember));
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesUpdate);

        var result = await CreateSut().UpdateAsync("WEB-12", new IssueDto { Title = "Changed", AssigneeId = formerMember });

        result.Success.Should().BeTrue();
        await _people.DidNotReceive().FindAsync(Arg.Any<ScopeRef>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await _repository.Received(1).UpdateAsync(Arg.Any<Guid>(), Arg.Is<IssueDto>(i => i.AssigneeName == "Name when assigned"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_RemovingTheAssignee_ClearsTheName()
    {
        GivenStored(Existing(_assigneeId));
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesUpdate);

        await CreateSut().UpdateAsync("WEB-12", new IssueDto { Title = "Changed", AssigneeId = null });

        await _repository.Received(1).UpdateAsync(Arg.Any<Guid>(), Arg.Is<IssueDto>(i => i.AssigneeId == null && i.AssigneeName == null), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_ANewAssigneeWhoIsNotAMember_IsAFieldError()
    {
        GivenStored(Existing());
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesUpdate);

        var result = await CreateSut().UpdateAsync("WEB-12", new IssueDto { Title = "Changed", AssigneeId = Guid.NewGuid() });

        result.FieldErrors.Should().ContainSingle(f => f.Field == "assigneeId");
        await _repository.DidNotReceive().UpdateAsync(Arg.Any<Guid>(), Arg.Any<IssueDto>(), Arg.Any<CancellationToken>());
    }

    // ── delete ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteAsync_ByAMember_IsRefusedNamingTheKey()
    {
        GivenStored(Existing());
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesCreate, ProjectPermissionKeys.IssuesUpdate);

        var result = await CreateSut().DeleteAsync("WEB-12");

        result.StatusCode.Should().Be(403);
        result.Errors.Should().Equal(ProjectPermissionKeys.IssuesDelete);
        await _repository.DidNotReceive().DeleteAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAsync_WithDelete_DeletesIt_AndPublishesTheEvent()
    {
        var existing = Existing();
        GivenStored(existing);
        GivenKeys(ProjectPermissionKeys.IssuesRead, ProjectPermissionKeys.IssuesDelete);

        var result = await CreateSut().DeleteAsync("WEB-12");

        result.Success.Should().BeTrue();
        await _repository.Received(1).DeleteAsync(existing.Id, Arg.Any<CancellationToken>());
        await _events.Received(1).PublishAsync(Arg.Is<EntityDeletedEvent<IssueDto>>(e => e.EntityId == existing.Id), Arg.Any<CancellationToken>());
    }
}
