using System.Reflection;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Validators;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Roles;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Attributes;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Events;
using Microsoft.Extensions.Logging.Abstractions;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using NSubstitute;
using CoreErrorCodes = GroundUp.Core.ErrorCodes;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-95: the role service's rules. Permissions are enforced by the authorization proxy (the
/// attributes are checked here, the proxy by its own tests and the integration tests).
/// </summary>
public sealed class RoleServiceTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly Guid CallerId = Guid.NewGuid();
    private static readonly RoleDto Editor = new(Guid.NewGuid(), "Editor", "Edits", RoleType.Application, TenantId, false);
    private static readonly RoleDto TenantAdmin = new(Guid.NewGuid(), AuthRoleNames.TenantAdmin, null, RoleType.Application, TenantId, true);

    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private static readonly Guid ParentId = Guid.NewGuid();
    private static readonly RoleDto ParentRole = new(Guid.NewGuid(), "Auditor", null, RoleType.Application, ParentId, false);
    private readonly ICurrentScope _currentScope = Substitute.For<ICurrentScope>();
    private readonly List<RoleDto> _known = [];
    private readonly IRoleRepository _roles = Substitute.For<IRoleRepository>();
    private readonly ITenantRepository _tenants = Substitute.For<ITenantRepository>();
    private readonly IUserRoleRepository _userRoles = Substitute.For<IUserRoleRepository>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IEventBus _eventBus = Substitute.For<IEventBus>();
    private readonly IPolicyRepository _policies = Substitute.For<IPolicyRepository>();
    private readonly IPermissionRepository _permissionCatalogue = Substitute.For<IPermissionRepository>();
    private readonly PermissionCacheVersions _cacheVersions = new();
    private readonly RoleService _sut;

    public RoleServiceTests()
    {
        _currentUser.UserId.Returns(CallerId);
        GivenCurrentScope(GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit.Tenant(TenantId));
        _roles.GetByIdAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.NotFound());
        GivenRole(Editor);
        GivenRole(TenantAdmin);
        GivenRole(ParentRole);
        _tenants.GetDefaultRoleIdAsync(TenantId, Arg.Any<CancellationToken>()).Returns(OperationResult<Guid?>.Ok(null));
        _tenants.SetDefaultRoleIdAsync(TenantId, Arg.Any<Guid?>(), Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());
        GivenUsage(new RoleUsageDto(0, 0, 0, false));
        _roles.GetCountsAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<RoleCountsDto>.Ok(new RoleCountsDto(0, 0, 0)));
        _roles.DeleteAsync(Editor.Id, Arg.Any<CancellationToken>()).Returns(OperationResult.Ok());

        // The unit of work runs the operation; an exception thrown inside propagates, as in the real one
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(call => RunAsync(call.Arg<Func<CancellationToken, Task>>()));

        // The caller holds auth.roles.assign but is not an admin
        _userRoles.GetByUserIdForTenantAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<List<UserRoleDto>>.Ok([]));
        _permissions.HasPermissionAsync(CallerId, PermissionKeysAuth.RolesAssign, Arg.Any<CancellationToken>()).Returns(true);
        GroundUp.Tests.Unit.Auth.TestHelpers.ScopeStubs.GivenAssignRight(_permissions, CallerId);

        _sut = CreateSut(withEventBus: true);
    }

    // ── Current tenant ────────────────────────────────────────────

    public static TheoryData<string> AllMethods => new()
    {
        "List", "Get", "Create", "Update", "Delete", "GetDefault", "SetDefault", "ClearDefault"
    };

    [Theory]
    [MemberData(nameof(AllMethods))]
    public async Task AnyMethod_NoCurrentScope_NotFound(string method)
    {
        // Only before the levels are synced; G3: no TENANT_REQUIRED, roles work at any scope
        GivenCurrentScope(null);

        var (status, _) = await CallAsync(method);

        status.Should().Be(404);
    }

    // ── Scopes (GU-105 task 8) ────────────────────────────────────

    [Fact]
    public async Task ListAsync_AtSystem_ListsAtTheSystemChain()
    {
        GivenCurrentScope(GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit.SystemScope);
        _roles.ListAtAsync(Arg.Any<ScopeChain>(), Arg.Any<FilterParams>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<ScopedRoleDto>>.Ok(new PaginatedData<ScopedRoleDto> { Items = [], PageNumber = 1, PageSize = 10, TotalRecords = 0 }));

        (await _sut.ListAsync(new FilterParams())).Success.Should().BeTrue();

        await _roles.Received(1).ListAtAsync(
            Arg.Is<ScopeChain>(c => c.Scope.LevelKey == ScopeLevelKeys.System), Arg.Any<FilterParams>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_AtSystem_CreatesASystemRole()
    {
        GivenCurrentScope(GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit.SystemScope);
        _roles.AddAsync(Arg.Any<RoleDto>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<RoleDto>.Ok(call.Arg<RoleDto>() with { Id = Guid.NewGuid() }, "Created", 201));

        var result = await _sut.CreateAsync(new CreateRoleDto("Operators", null, RoleType.Application));

        result.StatusCode.Should().Be(201);
        result.Data!.OwnerLevelKey.Should().Be(ScopeLevelKeys.System);
        result.Data.AssignableLevelKey.Should().Be(ScopeLevelKeys.System);
    }

    [Fact]
    public async Task CreateAsync_AtSystem_AssignableAtTenant_StoredForTheLevelBelow()
    {
        // GU-105 task 10: a role created at a scope may be assigned at a level below it
        GivenCurrentScope(GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit.SystemScope);
        _roles.AddAssignableAtAsync(Arg.Any<RoleDto>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<RoleDto>.Ok(call.Arg<RoleDto>() with { Id = Guid.NewGuid() }, "Created", 201));

        var result = await _sut.CreateAsync(new CreateRoleDto("Reviewer", null, RoleType.Application, ScopeLevelKeys.Tenant));

        result.StatusCode.Should().Be(201, result.Message);
        result.Data!.AssignableLevelKey.Should().Be(ScopeLevelKeys.Tenant);
        await _roles.Received(1).AddAssignableAtAsync(
            Arg.Any<RoleDto>(), GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit.TenantLevelId, Arg.Any<CancellationToken>());
        await _roles.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Theory]
    [InlineData("system")]
    [InlineData("galaxy")]
    public async Task CreateAsync_AssignableAtALevelAboveOrUnknown_BadRequest(string levelKey)
    {
        var result = await _sut.CreateAsync(new CreateRoleDto("Reviewer", null, RoleType.Application, levelKey));

        result.StatusCode.Should().Be(400);
        await _roles.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
        await _roles.DidNotReceiveWithAnyArgs().AddAssignableAtAsync(default!, default, default);
    }
    [Fact]
    public async Task GetAsync_RoleOwnedByTheParent_VisibleAndInherited()
    {
        var result = await _sut.GetAsync(ParentRole.Id);

        result.Success.Should().BeTrue();
        result.Data!.IsInherited.Should().BeTrue();
        result.Data.OwnerScopeId.Should().Be(ParentId);
    }

    [Theory]
    [InlineData("Update")]
    [InlineData("Delete")]
    [InlineData("Attach")]
    [InlineData("Detach")]
    public async Task Writes_RoleOwnedByTheParent_ForbiddenAndNothingChanged(string method)
    {
        var status = method switch
        {
            "Update" => (await _sut.UpdateAsync(ParentRole.Id, new UpdateRoleDto("Renamed", null))).StatusCode,
            "Delete" => (await _sut.DeleteAsync(ParentRole.Id)).StatusCode,
            "Attach" => (await _sut.AttachPolicyAsync(ParentRole.Id, Guid.NewGuid())).StatusCode,
            _ => (await _sut.DetachPolicyAsync(ParentRole.Id, Guid.NewGuid())).StatusCode
        };

        status.Should().Be(403);
        await _roles.DidNotReceiveWithAnyArgs().UpdateAsync(default, default!, default);
        await _roles.DidNotReceiveWithAnyArgs().DeleteAsync(default, default);
        await _roles.DidNotReceiveWithAnyArgs().AssignPolicyAsync(default, default, default!, default);
        await _roles.DidNotReceiveWithAnyArgs().RemovePolicyAsync(default, default, default);
    }

    [Fact]
    public async Task SetDefaultAsync_RoleOwnedByTheParent_Allowed()
    {
        // G1: the organization's setting changes, not the role
        var result = await _sut.SetDefaultAsync(ParentRole.Id);

        result.Success.Should().BeTrue();
        await _tenants.Received(1).SetDefaultRoleIdAsync(TenantId, ParentRole.Id, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DefaultRole_AtSystem_NoneAndCannotBeSet()
    {
        GivenCurrentScope(GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit.SystemScope);

        (await _sut.GetDefaultAsync()).Data.Should().BeNull();
        (await _sut.SetDefaultAsync(Editor.Id)).StatusCode.Should().BeOneOf(400, 404);
        await _tenants.DidNotReceiveWithAnyArgs().SetDefaultRoleIdAsync(default, default, default);
    }

    [Fact]
    public async Task AttachPolicyAsync_PolicyOwnedByTheParent_Attached()
    {
        // Requirement 4.3: a policy owned at the role's scope or above
        var policyId = Guid.NewGuid();
        _policies.GetDetailAsync(policyId, Arg.Is<ScopeChain>(c => c.Scope.Scope.ScopeId == TenantId), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PolicyDetailDto>.Ok(new PolicyDetailDto(policyId, "Parent readers", null, [], [])));
        _roles.AssignPolicyAsync(Editor.Id, policyId, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<RolePolicyDto>.Ok(new RolePolicyDto(Guid.NewGuid(), Editor.Id, policyId), "Created", 201));

        (await _sut.AttachPolicyAsync(Editor.Id, policyId)).StatusCode.Should().Be(201);
    }

    [Fact]
    public async Task AttachPolicyAsync_SystemOnlyPermissionsToATenantRole_RefusedWithTheKeys()
    {
        var policyId = Guid.NewGuid();
        var systemOnly = GroundUp.Tests.Unit.Auth.Permissions.PermissionDefinitions.SystemOnlyKey;
        _policies.GetDetailAsync(policyId, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PolicyDetailDto>.Ok(new PolicyDetailDto(policyId, "Platform", null,
                [new PolicyPermissionEntryDto(Guid.NewGuid(), systemOnly, systemOnly, null, "platform", "licenses", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Write, [], PermissionEffect.Allow)], [])));

        var result = await _sut.AttachPolicyAsync(Editor.Id, policyId);

        result.StatusCode.Should().Be(400);
        result.Errors.Should().Equal(systemOnly);
        await _roles.DidNotReceiveWithAnyArgs().AssignPolicyAsync(default, default, default!, default);
    }

    // ── List and get ──────────────────────────────────────────────

    [Fact]
    public async Task ListAsync_MapsTheScopedPage()
    {
        var filters = new FilterParams { SortBy = "policyCount desc", SearchTerm = "ed" };
        _roles.ListAtAsync(Arg.Any<ScopeChain>(), filters, Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<ScopedRoleDto>>.Ok(new PaginatedData<ScopedRoleDto>
            {
                Items = [Scoped(Editor) with { IsDefault = true, PolicyCount = 2, ActiveMemberCount = 1 }],
                PageNumber = 1,
                PageSize = 10,
                TotalRecords = 1
            }));

        var result = await _sut.ListAsync(filters);

        var row = result.Data!.Items.Should().ContainSingle().Subject;
        row.Id.Should().Be(Editor.Id);
        row.IsDefault.Should().BeTrue();
        row.PolicyCount.Should().Be(2);
        row.TenantId.Should().Be(TenantId);
        row.IsInherited.Should().BeFalse();
        result.Data.TotalRecords.Should().Be(1);
    }

    [Fact]
    public async Task GetAsync_FillsTheCounts()
    {
        _roles.GetAtAsync(Editor.Id, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<ScopedRoleDto>.Ok(Scoped(Editor) with { PolicyCount = 3, ActiveMemberCount = 5, PendingMemberCount = 2 }));

        var result = await _sut.GetAsync(Editor.Id);

        result.Data!.PolicyCount.Should().Be(3);
        result.Data.ActiveMemberCount.Should().Be(5);
        result.Data.PendingMemberCount.Should().Be(2);
    }

    [Fact]
    public async Task GetAsync_RoleOfAnotherTenant_NotFound()
    {
        var other = Editor with { Id = Guid.NewGuid(), TenantId = Guid.NewGuid() };
        GivenRole(other);

        (await _sut.GetAsync(other.Id)).StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task GetAsync_DefaultRole_IsDefault()
    {
        _roles.GetAtAsync(Editor.Id, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<ScopedRoleDto>.Ok(Scoped(Editor) with { IsDefault = true }));

        var result = await _sut.GetAsync(Editor.Id);

        result.Data.Should().Be(TenantRoleDto.From(Scoped(Editor) with { IsDefault = true }, TenantId));
    }

    // ── Create ────────────────────────────────────────────────────

    [Fact]
    public async Task CreateAsync_SystemType_Refused()
    {
        var result = await _sut.CreateAsync(new CreateRoleDto("Ops", null, RoleType.System));

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(CoreErrorCodes.ValidationFailed);
        await _roles.DidNotReceiveWithAnyArgs().AddAsync(default!, default);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CreateAsync_EmptyName_ValidationFailed(string name)
    {
        var result = await _sut.CreateAsync(new CreateRoleDto(name, null, RoleType.Application));

        result.StatusCode.Should().Be(400);
        result.ErrorCode.Should().Be(CoreErrorCodes.ValidationFailed);
    }

    [Fact]
    public async Task CreateAsync_NameTooLong_ValidationFailed()
        => (await _sut.CreateAsync(new CreateRoleDto(new string('a', 201), null, RoleType.Application))).StatusCode.Should().Be(400);

    [Fact]
    public async Task CreateAsync_Valid_TrimsAddsAndPublishes()
    {
        var created = new RoleDto(Guid.NewGuid(), "Viewer", null, RoleType.Custom, TenantId, false);
        _roles.AddAsync(Arg.Any<RoleDto>(), Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(created, "Created", 201));

        var result = await _sut.CreateAsync(new CreateRoleDto("  Viewer ", "  ", RoleType.Custom));

        result.StatusCode.Should().Be(201);
        result.Data.Should().Be(TenantRoleDto.From(created, isDefault: false) with
        {
            OwnerLevelKey = ScopeLevelKeys.Tenant, OwnerScopeId = TenantId, OwnerName = "Tenant " + TenantId, AssignableLevelKey = ScopeLevelKeys.Tenant
        });
        await _roles.Received(1).AddAsync(
            Arg.Is<RoleDto>(r => r.Name == "Viewer" && r.Description == null && r.RoleType == RoleType.Custom && r.TenantId == TenantId && !r.IsSystem),
            Arg.Any<CancellationToken>());
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<EntityCreatedEvent<RoleDto>>(e => e.Entity == created && e.TenantId == TenantId && e.UserId == CallerId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task CreateAsync_RepositoryConflict_RoleNameTaken()
    {
        _roles.AddAsync(Arg.Any<RoleDto>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<RoleDto>.Fail("conflict", 409, CoreErrorCodes.Conflict));

        var result = await _sut.CreateAsync(new CreateRoleDto("editor", null, RoleType.Application));

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(AuthErrorCodes.RoleNameTaken);
        await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<EntityCreatedEvent<RoleDto>>(default!, default);
    }

    [Fact]
    public async Task CreateAsync_EventHandlerFails_StillSucceeds()
    {
        _roles.AddAsync(Arg.Any<RoleDto>(), Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(Editor, "Created", 201));
        _eventBus.PublishAsync(Arg.Any<EntityCreatedEvent<RoleDto>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException(new InvalidOperationException("handler")));

        (await _sut.CreateAsync(new CreateRoleDto("Editor", null, RoleType.Application))).Success.Should().BeTrue();
    }

    // ── Update ────────────────────────────────────────────────────

    [Theory]
    [InlineData("Administrators")]
    [InlineData("tenantadmin")]
    [InlineData("TENANTADMIN")]
    public async Task UpdateAsync_BuiltInRoleWithAnotherName_RoleIsBuiltIn(string name)
    {
        var result = await _sut.UpdateAsync(TenantAdmin.Id, new UpdateRoleDto(name, null));

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(AuthErrorCodes.RoleIsBuiltIn);
        await _roles.DidNotReceiveWithAnyArgs().UpdateAsync(default, default!, default);
    }

    [Fact]
    public async Task UpdateAsync_BuiltInRoleNewDescription_ConflictBecauseEveryOrganizationSharesIt()
    {
        // GU-105: one built-in TenantAdmin, owned at System, for every tenant
        var result = await _sut.UpdateAsync(TenantAdmin.Id, new UpdateRoleDto($" {AuthRoleNames.TenantAdmin} ", "Runs the organization"));

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(AuthErrorCodes.RoleIsBuiltIn);
        await _roles.DidNotReceiveWithAnyArgs().UpdateAsync(default, default!, default);
    }

    [Fact]
    public async Task UpdateAsync_Rename_KeepsTypeAndTenantAndPublishes()
    {
        _roles.UpdateAsync(Editor.Id, Arg.Any<RoleDto>(), Arg.Any<CancellationToken>())
            .Returns(call => OperationResult<RoleDto>.Ok(call.Arg<RoleDto>()));
        // The role is read again after the change (counts and the default flag come with it)
        var fresh = Scoped(Editor with { Name = "Writer", Description = null }) with { IsDefault = true };
        _roles.GetAtAsync(Editor.Id, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<ScopedRoleDto>.Ok(Scoped(Editor)), OperationResult<ScopedRoleDto>.Ok(fresh));

        var result = await _sut.UpdateAsync(Editor.Id, new UpdateRoleDto("Writer", null));

        result.Data.Should().Be(TenantRoleDto.From(fresh, TenantId));
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<EntityUpdatedEvent<RoleDto>>(e => e.Entity.Name == "Writer" && e.TenantId == TenantId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task UpdateAsync_RepositoryConflict_RoleNameTaken()
    {
        _roles.UpdateAsync(Editor.Id, Arg.Any<RoleDto>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<RoleDto>.Fail("conflict", 409, CoreErrorCodes.Conflict));

        var result = await _sut.UpdateAsync(Editor.Id, new UpdateRoleDto("Viewer", null));

        result.ErrorCode.Should().Be(AuthErrorCodes.RoleNameTaken);
    }

    [Fact]
    public async Task UpdateAsync_InvalidName_ValidationFailed()
        => (await _sut.UpdateAsync(Editor.Id, new UpdateRoleDto(" ", null))).ErrorCode.Should().Be(CoreErrorCodes.ValidationFailed);

    [Fact]
    public async Task UpdateAsync_UnknownRole_NotFound()
        => (await _sut.UpdateAsync(Guid.NewGuid(), new UpdateRoleDto("X", null))).StatusCode.Should().Be(404);

    // ── Delete ────────────────────────────────────────────────────

    [Fact]
    public async Task DeleteAsync_BuiltInRole_RoleIsBuiltIn()
    {
        var result = await _sut.DeleteAsync(TenantAdmin.Id);

        result.ErrorCode.Should().Be(AuthErrorCodes.RoleIsBuiltIn);
        await _unitOfWork.DidNotReceiveWithAnyArgs().ExecuteInTransactionAsync(default!, default);
    }

    [Theory]
    [InlineData(3, 0, 0, false, "Held by 3 members.")]
    [InlineData(1, 0, 0, false, "Held by 1 member.")]
    [InlineData(0, 1, 0, false, "Used by 1 pending or expired invitation.")]
    [InlineData(0, 2, 0, false, "Used by 2 pending or expired invitations.")]
    [InlineData(0, 0, 2, false, "Used by 2 active join links.")]
    [InlineData(0, 0, 1, false, "Used by 1 active join link.")]
    [InlineData(0, 0, 0, true, "It is the organization's default role for new members.")]
    public async Task DeleteAsync_InUse_RoleInUseWithTheReason(int holders, int invitations, int links, bool isDefault, string reason)
    {
        GivenUsage(new RoleUsageDto(holders, invitations, links, isDefault));

        var result = await _sut.DeleteAsync(Editor.Id);

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(AuthErrorCodes.RoleInUse);
        result.Errors.Should().Equal(reason);
        await _roles.DidNotReceiveWithAnyArgs().DeleteAsync(default, default);
    }

    [Fact]
    public async Task DeleteAsync_SeveralUses_ListsEveryReason()
    {
        GivenUsage(new RoleUsageDto(2, 1, 1, true));

        var result = await _sut.DeleteAsync(Editor.Id);

        result.Errors.Should().HaveCount(4);
    }

    [Fact]
    public async Task DeleteAsync_Unused_DeletesInTheTransactionAndPublishes()
    {
        var result = await _sut.DeleteAsync(Editor.Id);

        result.Success.Should().BeTrue();
        Received.InOrder(() =>
        {
            _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>());
            _roles.GetUsageAsync(Editor.Id, Arg.Any<CancellationToken>());
            _roles.DeleteAsync(Editor.Id, Arg.Any<CancellationToken>());
        });
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<EntityDeletedEvent<RoleDto>>(e => e.EntityId == Editor.Id && e.TenantId == TenantId && e.UserId == CallerId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DeleteAsync_ForeignKeyRejectsTheDelete_RoleInUse()
    {
        _roles.DeleteAsync(Editor.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("in use", 409, CoreErrorCodes.Conflict));

        var result = await _sut.DeleteAsync(Editor.Id);

        result.StatusCode.Should().Be(409);
        result.ErrorCode.Should().Be(AuthErrorCodes.RoleInUse);
        await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<EntityDeletedEvent<RoleDto>>(default!, default);
    }

    [Fact]
    public async Task DeleteAsync_TransactionFails_ReturnsItsResult()
    {
        _unitOfWork.ExecuteInTransactionAsync(Arg.Any<Func<CancellationToken, Task>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("Unique constraint violation", 409));

        (await _sut.DeleteAsync(Editor.Id)).Success.Should().BeFalse();
        await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<EntityDeletedEvent<RoleDto>>(default!, default);
    }

    // ── Default role ──────────────────────────────────────────────

    [Fact]
    public async Task GetDefaultAsync_None_NullData()
    {
        var result = await _sut.GetDefaultAsync();

        result.Success.Should().BeTrue();
        result.Data.Should().BeNull();
    }

    [Fact]
    public async Task GetDefaultAsync_Set_ReturnsTheRole()
    {
        GivenDefault(Editor.Id);

        (await _sut.GetDefaultAsync()).Data.Should().Be(Expected(Editor, isDefault: true));
    }

    [Fact]
    public async Task SetDefaultAsync_BuiltInRole_RoleIsBuiltIn()
    {
        var result = await _sut.SetDefaultAsync(TenantAdmin.Id);

        result.ErrorCode.Should().Be(AuthErrorCodes.RoleIsBuiltIn);
        await _tenants.DidNotReceiveWithAnyArgs().SetDefaultRoleIdAsync(default, default, default);
    }

    [Fact]
    public async Task SetDefaultAsync_CallerMayNotGrantTheRole_PolicyRefusal()
    {
        _permissions.HasPermissionAsync(CallerId, PermissionKeysAuth.RolesAssign, Arg.Any<CancellationToken>()).Returns(false);
        _permissions.HasPermissionAtScopeAsync(CallerId, PermissionKeysAuth.RolesAssign, Arg.Any<GroundUp.Core.Scopes.ScopeRef>(), Arg.Any<CancellationToken>()).Returns(false);

        var result = await _sut.SetDefaultAsync(Editor.Id);

        result.StatusCode.Should().Be(403);
        await _tenants.DidNotReceiveWithAnyArgs().SetDefaultRoleIdAsync(default, default, default);
    }

    [Fact]
    public async Task SetDefaultAsync_RuleRefuses_PassesItsResultThrough()
    {
        var rule = Substitute.For<IRoleAssignmentRule>();
        rule.EvaluateAsync(Arg.Any<RoleAssignmentContext>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult.Fail("No defaults on Sundays", 403, "CUSTOM"));
        var sut = CreateSut([rule], withEventBus: true);

        var result = await sut.SetDefaultAsync(Editor.Id);

        result.ErrorCode.Should().Be("CUSTOM");
        await rule.Received(1).EvaluateAsync(
            Arg.Is<RoleAssignmentContext>(c => c.Source == RoleAssignmentSource.DefaultRole && c.Change == RoleChange.Assign),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetDefaultAsync_Allowed_SetsAndPublishes()
    {
        var result = await _sut.SetDefaultAsync(Editor.Id);

        result.Data.Should().Be(Expected(Editor, isDefault: true));
        await _tenants.Received(1).SetDefaultRoleIdAsync(TenantId, Editor.Id, Arg.Any<CancellationToken>());
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<EntityUpdatedEvent<RoleDto>>(e => e.Entity == Editor), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ClearDefaultAsync_Set_ClearsAndPublishes()
    {
        GivenDefault(Editor.Id);

        (await _sut.ClearDefaultAsync()).Success.Should().BeTrue();

        await _tenants.Received(1).SetDefaultRoleIdAsync(TenantId, null, Arg.Any<CancellationToken>());
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<EntityUpdatedEvent<RoleDto>>(e => e.Entity == Editor), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ClearDefaultAsync_None_SucceedsWithoutWriting()
    {
        (await _sut.ClearDefaultAsync()).Success.Should().BeTrue();

        await _tenants.DidNotReceiveWithAnyArgs().SetDefaultRoleIdAsync(default, default, default);
    }

    [Fact]
    public async Task NoEventBus_ChangesStillSucceed()
    {
        var sut = CreateSut(withEventBus: false);

        (await sut.DeleteAsync(Editor.Id)).Success.Should().BeTrue();
        (await sut.SetDefaultAsync(Editor.Id)).Success.Should().BeTrue();
    }

    // ── Policies (GU-96) ──────────────────────────────────────────

    private static readonly PolicyDetailDto EditorsPolicy = new(
        Guid.NewGuid(), "Editors", null,
        [
            new PolicyPermissionEntryDto(Guid.NewGuid(), "docs.read", "Read docs", null, "docs", "docs", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Read, [], GroundUp.Auth.Core.Enums.PermissionEffect.Allow),
            new PolicyPermissionEntryDto(Guid.NewGuid(), "docs.write", "Write docs", null, "docs", "docs", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Write, [], GroundUp.Auth.Core.Enums.PermissionEffect.Allow)
        ],
        []);

    [Theory]
    [InlineData("GetPolicies")]
    [InlineData("Attach")]
    [InlineData("Detach")]
    [InlineData("GetPermissions")]
    public async Task PolicyMethods_NoScopeOrRoleNotVisible_NotFound(string method)
    {
        GivenCurrentScope(null);
        (await CallPolicyMethodAsync(method)).Status.Should().Be(404);

        // A tenant's role is not visible at System
        GivenCurrentScope(GroundUp.Tests.Unit.Auth.TestHelpers.PermissionServiceKit.SystemScope);
        (await CallPolicyMethodAsync(method)).Status.Should().Be(404);
    }

    [Fact]
    public async Task GetPoliciesAsync_TenantAdmin_EmptyWithoutReading()
    {
        (await _sut.GetPoliciesAsync(TenantAdmin.Id)).Data.Should().BeEmpty();

        await _roles.DidNotReceiveWithAnyArgs().GetPoliciesForRoleAsync(default, default!, default);
    }

    [Fact]
    public async Task GetPoliciesAsync_SortedByName()
    {
        _roles.GetPoliciesForRoleAsync(Editor.Id, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>()).Returns(OperationResult<List<PolicyDto>>.Ok(
            [new PolicyDto(Guid.NewGuid(), "writers", null, TenantId), new PolicyDto(Guid.NewGuid(), "Readers", null, TenantId)]));

        (await _sut.GetPoliciesAsync(Editor.Id)).Data!.Select(p => p.Name).Should().Equal("Readers", "writers");
    }

    [Theory]
    [InlineData("Attach")]
    [InlineData("Detach")]
    public async Task AttachOrDetach_TenantAdmin_RoleIsBuiltIn(string method)
    {
        var (status, code) = method == "Attach"
            ? Result(await _sut.AttachPolicyAsync(TenantAdmin.Id, EditorsPolicy.Id))
            : Result(await _sut.DetachPolicyAsync(TenantAdmin.Id, EditorsPolicy.Id));

        status.Should().Be(409);
        code.Should().Be(AuthErrorCodes.RoleIsBuiltIn);
        await _roles.DidNotReceiveWithAnyArgs().AssignPolicyAsync(default, default, default!, default);
        await _roles.DidNotReceiveWithAnyArgs().RemovePolicyAsync(default, default, default);
    }

    [Fact]
    public async Task AttachPolicyAsync_PolicyNotInTheTenant_NotFound()
    {
        _policies.GetDetailAsync(EditorsPolicy.Id, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>()).Returns(OperationResult<PolicyDetailDto>.NotFound());

        (await _sut.AttachPolicyAsync(Editor.Id, EditorsPolicy.Id)).StatusCode.Should().Be(404);
        await _roles.DidNotReceiveWithAnyArgs().AssignPolicyAsync(default, default, default!, default);
    }

    [Fact]
    public async Task AttachPolicyAsync_CallerLacksAPermissionOfThePolicy_PermissionNotHeld()
    {
        GivenPolicy(EditorsPolicy);
        GivenCallerHolds("docs.read");

        var result = await _sut.AttachPolicyAsync(Editor.Id, EditorsPolicy.Id);

        result.ErrorCode.Should().Be(AuthErrorCodes.PermissionNotHeld);
        result.Errors.Should().Equal("docs.write");
        await _roles.DidNotReceiveWithAnyArgs().AssignPolicyAsync(default, default, default!, default);
        _cacheVersions.Current(TenantId).Should().Be(0);
    }

    [Fact]
    public async Task AttachPolicyAsync_PolicyDeniesAKeyTheCallerLacks_Allowed()
    {
        // GU-103: only the Allow keys grant anything; a Deny restricts and needs no hold
        var limits = EditorsPolicy with
        {
            Permissions =
            [
                EditorsPolicy.Permissions[0],
                EditorsPolicy.Permissions[1] with { Effect = GroundUp.Auth.Core.Enums.PermissionEffect.Deny }
            ]
        };
        GivenPolicy(limits);
        GivenCallerHolds("docs.read");
        _roles.AssignPolicyAsync(Editor.Id, limits.Id, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<RolePolicyDto>.Ok(new RolePolicyDto(Guid.NewGuid(), Editor.Id, limits.Id), "Created", 201));

        var result = await _sut.AttachPolicyAsync(Editor.Id, limits.Id);

        result.StatusCode.Should().Be(201, result.Message);
    }

    [Fact]
    public async Task AttachPolicyAsync_NewLink_BumpsAndPublishes()
    {
        GivenPolicy(EditorsPolicy);
        GivenCallerHolds("docs.read", "docs.write");
        var link = new RolePolicyDto(Guid.NewGuid(), Editor.Id, EditorsPolicy.Id);
        _roles.AssignPolicyAsync(Editor.Id, EditorsPolicy.Id, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>()).Returns(OperationResult<RolePolicyDto>.Ok(link, "Created", 201));

        var result = await _sut.AttachPolicyAsync(Editor.Id, EditorsPolicy.Id);

        result.StatusCode.Should().Be(201);
        result.Data.Should().Be(link);
        _cacheVersions.Current(TenantId).Should().Be(1);
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<EntityCreatedEvent<RolePolicyDto>>(e => e.Entity == link && e.TenantId == TenantId && e.UserId == CallerId),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AttachPolicyAsync_AlreadyAttached_NoBumpOrEvent()
    {
        GivenPolicy(EditorsPolicy);
        GivenCallerHolds("docs.read", "docs.write");
        _roles.AssignPolicyAsync(Editor.Id, EditorsPolicy.Id, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<RolePolicyDto>.Ok(new RolePolicyDto(Guid.NewGuid(), Editor.Id, EditorsPolicy.Id)));

        (await _sut.AttachPolicyAsync(Editor.Id, EditorsPolicy.Id)).StatusCode.Should().Be(200);

        _cacheVersions.Current(TenantId).Should().Be(0);
        await _eventBus.DidNotReceiveWithAnyArgs().PublishAsync<EntityCreatedEvent<RolePolicyDto>>(default!, default);
    }

    [Fact]
    public async Task AttachPolicyAsync_TenantAdminCaller_PassesTheGuard()
    {
        GivenPolicy(EditorsPolicy);
        _permissions.GetPermissionSummaryAsync(CallerId, Arg.Any<CancellationToken>()).Returns(new PermissionSummaryDto(true, []));
        _roles.AssignPolicyAsync(Editor.Id, EditorsPolicy.Id, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<RolePolicyDto>.Ok(new RolePolicyDto(Guid.NewGuid(), Editor.Id, EditorsPolicy.Id), "Created", 201));

        (await _sut.AttachPolicyAsync(Editor.Id, EditorsPolicy.Id)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task DetachPolicyAsync_NotAttached_NotFoundWithoutBump()
    {
        _roles.RemovePolicyAsync(Editor.Id, EditorsPolicy.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<RolePolicyDto>.NotFound());

        (await _sut.DetachPolicyAsync(Editor.Id, EditorsPolicy.Id)).StatusCode.Should().Be(404);
        _cacheVersions.Current(TenantId).Should().Be(0);
    }

    [Fact]
    public async Task DetachPolicyAsync_Attached_BumpsAndPublishes_WithoutTheGuard()
    {
        var link = new RolePolicyDto(Guid.NewGuid(), Editor.Id, EditorsPolicy.Id);
        _roles.RemovePolicyAsync(Editor.Id, EditorsPolicy.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<RolePolicyDto>.Ok(link));

        (await _sut.DetachPolicyAsync(Editor.Id, EditorsPolicy.Id)).Success.Should().BeTrue();

        _cacheVersions.Current(TenantId).Should().Be(1);
        await _permissions.DidNotReceiveWithAnyArgs().GetPermissionSummaryAsync(default, default);
        await _eventBus.Received(1).PublishAsync(
            Arg.Is<EntityDeletedEvent<RolePolicyDto>>(e => e.EntityId == link.Id), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DetachPolicyAsync_PolicyDeniesAKeyTheCallerLacks_PermissionNotHeld()
    {
        // GU-103: detaching lifts the policy's Denies for the role's holders
        GivenPolicy(EditorsPolicy with
        {
            Permissions = [EditorsPolicy.Permissions[0] with { Effect = GroundUp.Auth.Core.Enums.PermissionEffect.Deny }]
        });
        GivenCallerHolds();

        var result = await _sut.DetachPolicyAsync(Editor.Id, EditorsPolicy.Id);

        result.ErrorCode.Should().Be(AuthErrorCodes.PermissionNotHeld);
        result.Errors.Should().Equal("docs.read");
        await _roles.DidNotReceiveWithAnyArgs().RemovePolicyAsync(default, default, default);
    }

    [Fact]
    public async Task DetachPolicyAsync_PolicyOnlyAllows_NoHoldNeeded()
    {
        GivenPolicy(EditorsPolicy);
        GivenCallerHolds();
        _roles.RemovePolicyAsync(Editor.Id, EditorsPolicy.Id, Arg.Any<CancellationToken>())
            .Returns(OperationResult<RolePolicyDto>.Ok(new RolePolicyDto(Guid.NewGuid(), Editor.Id, EditorsPolicy.Id)));

        (await _sut.DetachPolicyAsync(Editor.Id, EditorsPolicy.Id)).Success.Should().BeTrue();
    }

    [Fact]
    public async Task GetPermissionsAsync_DeniedKeys_ListDeniedByAndNotGrantedBy()
    {
        var readers = Guid.NewGuid();
        var limits = Guid.NewGuid();
        _roles.GetPermissionGrantsAsync(Editor.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<List<RoleGrantDto>>.Ok(
        [
            new RoleGrantDto("docs.read", readers, "Readers"),
            new RoleGrantDto("docs.read", limits, "Limits", GroundUp.Auth.Core.Enums.PermissionEffect.Deny)
        ]));
        _permissionCatalogue.GetByKeysAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<PermissionDto>>.Ok([new PermissionDto(Guid.NewGuid(), "docs.read", "Read docs", null, "docs", "docs", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Read, [])]));

        var permission = (await _sut.GetPermissionsAsync(Editor.Id)).Data!.Permissions.Single();

        permission.GrantedBy.Should().Equal(new EntityRefDto(readers, "Readers"));
        permission.DeniedBy.Should().Equal(new EntityRefDto(limits, "Limits"));
    }

    [Fact]
    public async Task GetPermissionsAsync_TenantAdmin_AllPermissions()
    {
        var result = await _sut.GetPermissionsAsync(TenantAdmin.Id);

        result.Data.Should().BeEquivalentTo(new RolePermissionsDto(TenantAdmin.Id, true, []));
    }

    [Fact]
    public async Task GetPermissionsAsync_GroupsByKeyWithTheGrantingPolicies()
    {
        var readers = Guid.NewGuid();
        var writers = Guid.NewGuid();
        _roles.GetPermissionGrantsAsync(Editor.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<List<RoleGrantDto>>.Ok(
        [
            new RoleGrantDto("docs.write", writers, "Writers"),
            new RoleGrantDto("docs.read", writers, "Writers"),
            new RoleGrantDto("docs.read", readers, "Readers")
        ]));
        _permissionCatalogue.GetByKeysAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<PermissionDto>>.Ok(
                [new PermissionDto(Guid.NewGuid(), "docs.read", "Read docs", null, "docs", "docs", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Read, []), new PermissionDto(Guid.NewGuid(), "docs.write", "Write docs", null, "docs", "docs", GroundUp.Auth.Core.Enums.PermissionAccessLevel.Write, [])]));

        var result = (await _sut.GetPermissionsAsync(Editor.Id)).Data!;

        result.AllPermissions.Should().BeFalse();
        result.Permissions.Select(p => p.Key).Should().Equal("docs.read", "docs.write");
        result.Permissions[0].Name.Should().Be("Read docs");
        result.Permissions[0].GrantedBy.Should().Equal(new EntityRefDto(readers, "Readers"), new EntityRefDto(writers, "Writers"));
        result.Permissions[1].GrantedBy.Should().Equal(new EntityRefDto(writers, "Writers"));
    }

    private void GivenPolicy(PolicyDetailDto policy)
    {
        _policies.GetDetailAsync(policy.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<PolicyDetailDto>.Ok(policy));
        _policies.GetDetailAsync(policy.Id, Arg.Any<ScopeChain>(), Arg.Any<CancellationToken>()).Returns(OperationResult<PolicyDetailDto>.Ok(policy));
    }

    private void GivenCallerHolds(params string[] keys)
        => _permissions.GetPermissionSummaryAsync(CallerId, Arg.Any<CancellationToken>()).Returns(new PermissionSummaryDto(false, keys.ToList()));

    private static (int Status, string? Code) Result<T>(OperationResult<T> r) => (r.StatusCode, r.ErrorCode);

    private static (int Status, string? Code) Result(OperationResult r) => (r.StatusCode, r.ErrorCode);

    private async Task<(int Status, string? Code)> CallPolicyMethodAsync(string method) => method switch
    {
        "GetPolicies" => Result(await _sut.GetPoliciesAsync(Editor.Id)),
        "Attach" => Result(await _sut.AttachPolicyAsync(Editor.Id, EditorsPolicy.Id)),
        "Detach" => Result(await _sut.DetachPolicyAsync(Editor.Id, EditorsPolicy.Id)),
        "GetPermissions" => Result(await _sut.GetPermissionsAsync(Editor.Id)),
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, null)
    };

    // ── Permissions on the interface ──────────────────────────────

    [Theory]
    [InlineData(nameof(IRoleService.ListAsync), PermissionKeysAuth.RolesRead)]
    [InlineData(nameof(IRoleService.GetAsync), PermissionKeysAuth.RolesRead)]
    [InlineData(nameof(IRoleService.GetDefaultAsync), PermissionKeysAuth.RolesRead)]
    [InlineData(nameof(IRoleService.CreateAsync), PermissionKeysAuth.RolesCreate)]
    [InlineData(nameof(IRoleService.UpdateAsync), PermissionKeysAuth.RolesUpdate)]
    [InlineData(nameof(IRoleService.SetDefaultAsync), PermissionKeysAuth.RolesUpdate)]
    [InlineData(nameof(IRoleService.ClearDefaultAsync), PermissionKeysAuth.RolesUpdate)]
    [InlineData(nameof(IRoleService.DeleteAsync), PermissionKeysAuth.RolesDelete)]
    [InlineData(nameof(IRoleService.GetPoliciesAsync), PermissionKeysAuth.RolesRead)]
    [InlineData(nameof(IRoleService.GetPermissionsAsync), PermissionKeysAuth.RolesRead)]
    [InlineData(nameof(IRoleService.AttachPolicyAsync), PermissionKeysAuth.RolePoliciesCreate)]
    [InlineData(nameof(IRoleService.DetachPolicyAsync), PermissionKeysAuth.RolePoliciesDelete)]
    public void Interface_MethodRequiresPermission(string method, string permission)
    {
        var attribute = typeof(IRoleService).GetMethod(method)!.GetCustomAttribute<RequiresPermissionAttribute>();

        attribute.Should().NotBeNull();
        attribute!.Permissions.Should().Equal(permission);
    }

    [Fact]
    public void Interface_EveryMethodHasAPermission()
        => typeof(IRoleService).GetMethods()
            .Should().OnlyContain(m => m.GetCustomAttribute<RequiresPermissionAttribute>() != null);

    // ── Helpers ───────────────────────────────────────────────────

    private async Task<(int Status, string? Code)> CallAsync(string method)
    {
        switch (method)
        {
            case "List": { var r = await _sut.ListAsync(new FilterParams()); return (r.StatusCode, r.ErrorCode); }
            case "Get": { var r = await _sut.GetAsync(Editor.Id); return (r.StatusCode, r.ErrorCode); }
            case "Create": { var r = await _sut.CreateAsync(new CreateRoleDto("Viewer", null, RoleType.Application)); return (r.StatusCode, r.ErrorCode); }
            case "Update": { var r = await _sut.UpdateAsync(Editor.Id, new UpdateRoleDto("Writer", null)); return (r.StatusCode, r.ErrorCode); }
            case "Delete": { var r = await _sut.DeleteAsync(Editor.Id); return (r.StatusCode, r.ErrorCode); }
            case "GetDefault": { var r = await _sut.GetDefaultAsync(); return (r.StatusCode, r.ErrorCode); }
            case "SetDefault": { var r = await _sut.SetDefaultAsync(Editor.Id); return (r.StatusCode, r.ErrorCode); }
            case "ClearDefault": { var r = await _sut.ClearDefaultAsync(); return (r.StatusCode, r.ErrorCode); }
            default: throw new ArgumentOutOfRangeException(nameof(method), method, null);
        }
    }

    private static async Task<OperationResult> RunAsync(Func<CancellationToken, Task> operation)
    {
        await operation(CancellationToken.None);
        return OperationResult.Ok();
    }

    /// <summary>A role the repositories know: by id (the bridge) and at a scope (visible on its owner's chain).</summary>
    private void GivenRole(RoleDto role)
    {
        _roles.GetByIdAsync(role.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(role));
        _roles.FindByIdAnyTenantAsync(role.Id, Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(OperationResult<RoleDto>.Ok(role));
        _known.Add(role);
        _roles.WithScopedRoles([.. _known]);
    }

    private void GivenCurrentScope(GroundUp.Core.Scopes.ScopeRef? scope)
        => _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns(scope);

    /// <summary>The role as the repository shows it at the tenant (owned there, or a built-in owned at System).</summary>
    private static ScopedRoleDto Scoped(RoleDto role)
        => new(role.Id, role.Name, role.Description, role.RoleType, role.IsSystem, ScopeLevelKeys.Tenant,
            role.IsSystem ? ScopeLevelKeys.System : ScopeLevelKeys.Tenant, role.IsSystem ? ScopeIds.System : role.TenantId,
            "Owner", role.IsSystem, false, 0, 0, 0);

    /// <summary>What the service returns for a role owned at the current tenant, as the stubs project it.</summary>
    private static TenantRoleDto Expected(RoleDto role, bool isDefault)
        => TenantRoleDto.From(role, isDefault) with
        {
            OwnerLevelKey = ScopeLevelKeys.Tenant, OwnerScopeId = role.TenantId, OwnerName = "Owner", IsInherited = false, AssignableLevelKey = ScopeLevelKeys.Tenant
        };

    private void GivenDefault(Guid roleId)
        => _tenants.GetDefaultRoleIdAsync(TenantId, Arg.Any<CancellationToken>()).Returns(OperationResult<Guid?>.Ok(roleId));

    private void GivenUsage(RoleUsageDto usage)
        => _roles.GetUsageAsync(Editor.Id, Arg.Any<CancellationToken>()).Returns(OperationResult<RoleUsageDto>.Ok(usage));

    private RoleService CreateSut(IReadOnlyList<IRoleAssignmentRule>? rules = null, bool withEventBus = true)
        => new(
            _currentUser, _currentScope, GroundUp.Tests.Unit.Auth.TestHelpers.ScopeStubs.Chains(new Dictionary<Guid, Guid> { [TenantId] = ParentId }), _roles, _tenants,
            new RoleGrantPolicy(_userRoles, GroundUp.Tests.Unit.Auth.TestHelpers.RoleRepositoryStubs.WithoutGrants(_roles), _permissions, GroundUp.Tests.Unit.Auth.TestHelpers.ScopeStubs.Chains(new Dictionary<Guid, Guid> { [TenantId] = ParentId }), GroundUp.Tests.Unit.Auth.TestHelpers.ScopeStubs.Registry(), rules ?? []),
            _unitOfWork, new CreateRoleDtoValidator(), new UpdateRoleDtoValidator(),
            _policies, _permissionCatalogue, GroundUp.Tests.Unit.Auth.Permissions.PermissionDefinitions.CatalogWithASystemOnlyKey(), new PermissionHoldGuard(_permissions), _cacheVersions,
            NullLogger<RoleService>.Instance, withEventBus ? _eventBus : null, GroundUp.Tests.Unit.Auth.TestHelpers.ScopeStubs.Registry());
}
