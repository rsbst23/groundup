using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Session;
using GroundUp.Auth.Services.Token;
using GroundUp.Core;
using GroundUp.Core.Results;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Services.Token;

public sealed class AuthSessionServiceTests
{
    private readonly IUserTenantRepository _userTenantRepository;
    private readonly ITenantRepository _tenantRepository;
    private readonly ITokenService _tokenService;
    private readonly ISessionPolicyProvider _sessionPolicyProvider;
    private readonly AuthSessionService _sut;

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _tenantId1 = Guid.NewGuid();
    private readonly Guid _tenantId2 = Guid.NewGuid();
    private readonly DateTimeOffset _originalAuthTime = DateTimeOffset.UtcNow.AddMinutes(-30);

    private readonly IUserRepository _userRepository = Substitute.For<IUserRepository>();

    public AuthSessionServiceTests()
    {
        _userTenantRepository = Substitute.For<IUserTenantRepository>();
        _tenantRepository = Substitute.For<ITenantRepository>();
        _tokenService = Substitute.For<ITokenService>();

        _sessionPolicyProvider = Substitute.For<ISessionPolicyProvider>();
        var defaultPolicy = new SessionPolicy(TimeSpan.FromMinutes(60), TimeSpan.FromMinutes(480));
        _sessionPolicyProvider.GetSystemPolicyAsync(Arg.Any<CancellationToken>()).Returns(defaultPolicy);
        _sessionPolicyProvider.GetPolicyForTenantAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(defaultPolicy);

        _sut = new AuthSessionService(
            _userTenantRepository,
            _tenantRepository,
            _tokenService,
            _sessionPolicyProvider,
            _userRepository,
            Substitute.For<GroundUp.Core.Abstractions.IScopeLevelRegistry>(),
            Substitute.For<GroundUp.Core.Abstractions.IScopeChainService>(),
            [],
            Substitute.For<IMembershipRepository>(),
            Substitute.For<IPermissionService>());

        // Default token generation returns a token
        _tokenService.GenerateTokenAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<IEnumerable<System.Security.Claims.Claim>?>())
            .Returns(callInfo => $"token-for-{callInfo.ArgAt<Guid>(0)}-{callInfo.ArgAt<Guid>(1)}");
    }

    // --- SetTenantForExternalUserAsync ---

    [Fact]
    public async Task SetTenantForExternalUserAsync_UnknownSubject_404WithUserNotFoundCode()
    {
        _userRepository.GetByExternalUserIdAsync("kc|unknown", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.NotFound());

        var result = await _sut.SetTenantForExternalUserAsync("kc|unknown", null);

        Assert.Equal(404, result.StatusCode);
        Assert.Equal(ErrorCodes.UserNotFound, result.ErrorCode);
        Assert.Equal("User not found.", result.Message);
    }

    [Fact]
    public async Task SetTenantForExternalUserAsync_KnownSubject_SelectsTenantForThatUser()
    {
        _userRepository.GetByExternalUserIdAsync("kc|known", Arg.Any<string?>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<UserDto>.Ok(new UserDto(_userId, "kc|known", "u@example.com", "U", true)));
        var tenantId = Guid.NewGuid();
        SetupMemberships(new List<UserTenantDto> { new(Guid.NewGuid(), _userId, tenantId, "kc|known", MembershipStatus.Active) });

        var result = await _sut.SetTenantForExternalUserAsync("kc|known", tenantId);

        Assert.True(result.Success, result.Message);
        Assert.Equal($"token-for-{_userId}-{tenantId}", result.Data!.Token);
    }

    // --- SetTenantAsync: No memberships ---

    [Fact]
    public async Task SetTenantAsync_NoMemberships_ReturnsForbidden()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>());

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
    }

    [Fact]
    public async Task SetTenantAsync_MembershipQueryFails_ReturnsForbidden()
    {
        // Arrange
        _userTenantRepository.GetAllMembershipsForUserAsync(_userId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserTenantDto>>.Fail("DB error", 500));

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
    }

    // --- SetTenantAsync: Tenant-level memberships only (GU-105 G10) ---

    [Fact]
    public async Task SetTenantAsync_SystemAndOneTenantMembership_AutoSelectsTheTenant()
    {
        // Arrange: a System Admin's System membership is not a tenant to choose
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, GroundUp.Core.Scopes.ScopeIds.System, "ext-1", MembershipStatus.Active),
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active)
        });

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert
        Assert.True(result.Success);
        Assert.False(result.Data!.SelectionRequired);
        await _tokenService.Received(1).GenerateTokenAsync(_userId, _tenantId1, Arg.Any<IEnumerable<System.Security.Claims.Claim>?>());
    }

    [Fact]
    public async Task SetTenantAsync_OnlySystemMembership_ForbiddenAndSystemNotSelectable()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, GroundUp.Core.Scopes.ScopeIds.System, "ext-1", MembershipStatus.Active)
        });

        // Act
        var auto = await _sut.SetTenantAsync(_userId, null);
        var explicitSystem = await _sut.SetTenantAsync(_userId, GroundUp.Core.Scopes.ScopeIds.System);

        // Assert
        Assert.Equal(403, auto.StatusCode);
        Assert.Equal(403, explicitSystem.StatusCode);
    }

    // --- SetTenantAsync: Single tenant auto-select ---

    [Fact]
    public async Task SetTenantAsync_SingleTenant_NullTenantId_AutoSelectsAndReturnsToken()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active)
        });

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert
        Assert.True(result.Success);
        Assert.False(result.Data!.SelectionRequired);
        Assert.Null(result.Data.AvailableTenants);
        Assert.NotNull(result.Data.Token);
    }

    [Fact]
    public async Task SetTenantAsync_SingleTenant_AutoSelect_CallsTokenServiceWithCorrectTenant()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active)
        });

        // Act
        await _sut.SetTenantAsync(_userId, null);

        // Assert
        await _tokenService.Received(1).GenerateTokenAsync(_userId, _tenantId1, Arg.Any<IEnumerable<System.Security.Claims.Claim>?>());
    }

    [Fact]
    public async Task SetTenantAsync_SingleTenant_TokenGenerationFails_ReturnsNotFound()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active)
        });
        _tokenService.GenerateTokenAsync(_userId, _tenantId1, Arg.Any<IEnumerable<System.Security.Claims.Claim>?>())
            .Returns((string?)null);

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(404, result.StatusCode);
    }

    // --- SetTenantAsync: Multiple tenants ---

    [Fact]
    public async Task SetTenantAsync_MultipleTenants_NullTenantId_ReturnsSelectionRequired()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active),
            new(Guid.NewGuid(), _userId, _tenantId2, "ext-2", MembershipStatus.Active)
        });
        SetupTenants(
            new TenantDto(_tenantId1, "Tenant One", "tenant-one", TenantType.Standard, OnboardingMode.InviteOnly, null, null, true),
            new TenantDto(_tenantId2, "Tenant Two", "tenant-two", TenantType.Standard, OnboardingMode.InviteOnly, null, null, true)
        );

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert
        Assert.True(result.Success);
        Assert.True(result.Data!.SelectionRequired);
        Assert.Null(result.Data.Token);
        Assert.NotNull(result.Data.AvailableTenants);
        Assert.Equal(2, result.Data.AvailableTenants.Count);
    }

    [Fact]
    public async Task SetTenantAsync_MultipleTenants_ReturnsTenantNames()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active),
            new(Guid.NewGuid(), _userId, _tenantId2, "ext-2", MembershipStatus.Active)
        });
        SetupTenants(
            new TenantDto(_tenantId1, "Tenant One", "tenant-one", TenantType.Standard, OnboardingMode.InviteOnly, null, null, true),
            new TenantDto(_tenantId2, "Tenant Two", "tenant-two", TenantType.Standard, OnboardingMode.InviteOnly, null, null, true)
        );

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert
        var tenantNames = result.Data!.AvailableTenants!.Select(t => t.Name).ToList();
        Assert.Contains("Tenant One", tenantNames);
        Assert.Contains("Tenant Two", tenantNames);
    }

    // --- SetTenantAsync: Explicit tenant selection ---

    [Fact]
    public async Task SetTenantAsync_ExplicitTenantId_UserIsMember_ReturnsToken()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active),
            new(Guid.NewGuid(), _userId, _tenantId2, "ext-2", MembershipStatus.Active)
        });

        // Act
        var result = await _sut.SetTenantAsync(_userId, _tenantId1);

        // Assert
        Assert.True(result.Success);
        Assert.False(result.Data!.SelectionRequired);
        Assert.NotNull(result.Data.Token);
    }

    [Fact]
    public async Task SetTenantAsync_ExplicitTenantId_UserNotMember_ReturnsForbidden()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active)
        });
        var nonMemberTenantId = Guid.NewGuid();

        // Act
        var result = await _sut.SetTenantAsync(_userId, nonMemberTenantId);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
        Assert.Contains("does not belong", result.Message);
    }

    // --- RefreshTokenAsync ---

    [Fact]
    public async Task RefreshTokenAsync_UserStillMember_ReturnsNewToken()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active)
        });

        // Act
        var result = await _sut.RefreshTokenAsync(_userId, _tenantId1, _originalAuthTime);

        // Assert
        Assert.True(result.Success);
        Assert.NotNull(result.Data);
    }

    [Fact]
    public async Task RefreshTokenAsync_UserNoLongerMember_ReturnsForbidden()
    {
        // Arrange — user has memberships but not for the requested tenant
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId2, "ext-2", MembershipStatus.Active)
        });

        // Act
        var result = await _sut.RefreshTokenAsync(_userId, _tenantId1, _originalAuthTime);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
    }

    [Fact]
    public async Task RefreshTokenAsync_MembershipQueryFails_ReturnsForbidden()
    {
        // Arrange
        _userTenantRepository.GetAllMembershipsForUserAsync(_userId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserTenantDto>>.Fail("DB error", 500));

        // Act
        var result = await _sut.RefreshTokenAsync(_userId, _tenantId1, _originalAuthTime);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
    }

    [Fact]
    public async Task RefreshTokenAsync_TokenGenerationFails_ReturnsNotFound()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active)
        });
        _tokenService.GenerateTokenAsync(_userId, _tenantId1, Arg.Any<IEnumerable<System.Security.Claims.Claim>?>())
            .Returns((string?)null);

        // Act
        var result = await _sut.RefreshTokenAsync(_userId, _tenantId1, _originalAuthTime);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(404, result.StatusCode);
    }

    [Fact]
    public async Task RefreshTokenAsync_ReValidatesMembership_BeforeGeneratingToken()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active)
        });

        // Act
        await _sut.RefreshTokenAsync(_userId, _tenantId1, _originalAuthTime);

        // Assert — membership was queried
        await _userTenantRepository.Received(1).GetAllMembershipsForUserAsync(_userId, Arg.Any<CancellationToken>());
        // And token was generated for the correct tenant
        await _tokenService.Received(1).GenerateTokenAsync(_userId, _tenantId1, Arg.Any<IEnumerable<System.Security.Claims.Claim>?>());
    }

    // --- Inactive membership tests (security-critical) ---

    [Fact]
    public async Task SetTenantAsync_OnlyInactiveMembership_NullTenantId_ReturnsForbidden()
    {
        // Arrange — user has one membership, but it's inactive
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", Status: MembershipStatus.Inactive)
        });

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert — inactive memberships are filtered out, leaving zero → Forbidden
        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
    }

    [Fact]
    public async Task SetTenantAsync_ExplicitTenantId_InactiveMembership_ReturnsForbidden()
    {
        // Arrange — user has only an inactive membership for the requested tenant
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", Status: MembershipStatus.Inactive),
            new(Guid.NewGuid(), _userId, _tenantId2, "ext-2", Status: MembershipStatus.Active)
        });

        // Act — request the inactive tenant
        var result = await _sut.SetTenantAsync(_userId, _tenantId1);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
    }

    [Fact]
    public async Task SetTenantAsync_MixedActiveAndInactive_NullTenantId_AutoSelectsOnlyActive()
    {
        // Arrange — one inactive, one active membership → only the active one counts as "single"
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", Status: MembershipStatus.Inactive),
            new(Guid.NewGuid(), _userId, _tenantId2, "ext-2", Status: MembershipStatus.Active)
        });

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert — auto-selects the active tenant, no selection list
        Assert.True(result.Success);
        Assert.False(result.Data!.SelectionRequired);
        await _tokenService.Received(1).GenerateTokenAsync(_userId, _tenantId2, Arg.Any<IEnumerable<System.Security.Claims.Claim>?>());
    }

    [Fact]
    public async Task RefreshTokenAsync_InactiveMembership_ReturnsForbidden()
    {
        // Arrange — membership exists but is inactive
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", Status: MembershipStatus.Inactive)
        });

        // Act
        var result = await _sut.RefreshTokenAsync(_userId, _tenantId1, _originalAuthTime);

        // Assert — inactive memberships cannot refresh
        Assert.False(result.Success);
        Assert.Equal(403, result.StatusCode);
    }

    // --- Tenant lookup failure ---

    [Fact]
    public async Task SetTenantAsync_MultipleTenants_TenantLookupFails_ReturnsError()
    {
        // Arrange — multi-tenant case, but the tenant repository fails to load details
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active),
            new(Guid.NewGuid(), _userId, _tenantId2, "ext-2", MembershipStatus.Active)
        });
        _tenantRepository.GetByIdsBypassFilterAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<TenantDto>>.Fail("DB connection lost", 500));

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert — surfaces the error rather than returning an empty selection list
        Assert.False(result.Success);
        Assert.Equal(500, result.StatusCode);
    }

    [Fact]
    public async Task SetTenantAsync_MultipleTenants_OneTenantMissing_OnlyReturnsFound()
    {
        // Arrange — user has 2 memberships, but tenant repo only returns 1 (other was hard-deleted)
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active),
            new(Guid.NewGuid(), _userId, _tenantId2, "ext-2", MembershipStatus.Active)
        });
        // Only one tenant resolves
        _tenantRepository.GetByIdsBypassFilterAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<TenantDto>>.Ok(new List<TenantDto>
            {
                new(_tenantId1, "Tenant One", "tenant-one", TenantType.Standard, OnboardingMode.InviteOnly, null, null, true)
            }));

        // Act
        var result = await _sut.SetTenantAsync(_userId, null);

        // Assert — returns the one we found
        Assert.True(result.Success);
        Assert.True(result.Data!.SelectionRequired);
        Assert.Single(result.Data.AvailableTenants!);
        Assert.Equal(_tenantId1, result.Data.AvailableTenants![0].Id);
    }

    // --- SetTenantAsync: absolute session lifetime ---

    [Fact]
    public async Task SetTenantAsync_SessionPastAbsoluteLifetime_ReturnsUnauthorizedAndIssuesNoToken()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto> { new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active) });
        var tooOld = DateTimeOffset.UtcNow.AddMinutes(-481);

        // Act
        var result = await _sut.SetTenantAsync(_userId, _tenantId1, tooOld);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(401, result.StatusCode);
        await _tokenService.DidNotReceive().GenerateTokenAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<IEnumerable<System.Security.Claims.Claim>?>());
    }

    [Fact]
    public async Task SetTenantAsync_SessionJustInsideAbsoluteLifetime_IssuesToken()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto> { new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active) });
        var justInside = DateTimeOffset.UtcNow.AddMinutes(-479);

        // Act
        var result = await _sut.SetTenantAsync(_userId, _tenantId1, justInside);

        // Assert
        Assert.True(result.Success);
        Assert.NotNull(result.Data!.Token);
    }

    [Fact]
    public async Task SetTenantAsync_SessionPastAbsoluteLifetime_ReturnsReauthRequiredCode()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto> { new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active) });

        // Act
        var result = await _sut.SetTenantAsync(_userId, _tenantId1, DateTimeOffset.UtcNow.AddMinutes(-481));

        // Assert
        Assert.Equal(ErrorCodes.ReauthRequired, result.ErrorCode);
    }

    [Fact]
    public async Task SetTenantAsync_SelectedTenantHasStricterCap_ReturnsReauthRequired()
    {
        // Arrange: System allows 480 minutes, this tenant only 60. The session is 90 minutes old.
        SetupMemberships(new List<UserTenantDto> { new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active) });
        _sessionPolicyProvider.GetPolicyForTenantAsync(_tenantId1, Arg.Any<CancellationToken>())
            .Returns(new SessionPolicy(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(60)));

        // Act
        var result = await _sut.SetTenantAsync(_userId, _tenantId1, DateTimeOffset.UtcNow.AddMinutes(-90));

        // Assert
        Assert.False(result.Success);
        Assert.Equal(401, result.StatusCode);
        Assert.Equal(ErrorCodes.ReauthRequired, result.ErrorCode);
        await _tokenService.DidNotReceive().GenerateTokenAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<IEnumerable<System.Security.Claims.Claim>?>());
    }

    [Fact]
    public async Task SetTenantAsync_OtherTenantHasStricterCap_SelectedTenantIssuesToken()
    {
        // Arrange: only tenant 2 is strict; the user selects tenant 1
        SetupMemberships(new List<UserTenantDto>
        {
            new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active),
            new(Guid.NewGuid(), _userId, _tenantId2, "ext-2", MembershipStatus.Active)
        });
        _sessionPolicyProvider.GetPolicyForTenantAsync(_tenantId2, Arg.Any<CancellationToken>())
            .Returns(new SessionPolicy(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(60)));

        // Act
        var result = await _sut.SetTenantAsync(_userId, _tenantId1, DateTimeOffset.UtcNow.AddMinutes(-90));

        // Assert
        Assert.True(result.Success);
        Assert.NotNull(result.Data!.Token);
    }

    [Fact]
    public async Task SetTenantAsync_AutoSelectedTenantHasStricterCap_ReturnsReauthRequired()
    {
        // Arrange: no tenant named, one membership, and that tenant's cap has passed
        SetupMemberships(new List<UserTenantDto> { new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active) });
        _sessionPolicyProvider.GetPolicyForTenantAsync(_tenantId1, Arg.Any<CancellationToken>())
            .Returns(new SessionPolicy(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(60)));

        // Act
        var result = await _sut.SetTenantAsync(_userId, null, DateTimeOffset.UtcNow.AddMinutes(-90));

        // Assert
        Assert.Equal(ErrorCodes.ReauthRequired, result.ErrorCode);
    }

    [Fact]
    public async Task SetTenantAsync_NoOriginalAuthTime_SkipsCapCheck()
    {
        // Arrange: first issuance from an identity-provider token
        SetupMemberships(new List<UserTenantDto> { new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active) });

        // Act
        var result = await _sut.SetTenantAsync(_userId, _tenantId1);

        // Assert
        Assert.True(result.Success);
        await _sessionPolicyProvider.DidNotReceive().GetPolicyForTenantAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    // --- RefreshTokenAsync: absolute cap ---

    [Fact]
    public async Task RefreshTokenAsync_SessionPastTenantCap_ReturnsReauthRequiredAndIssuesNoToken()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto> { new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active) });
        _sessionPolicyProvider.GetPolicyForTenantAsync(_tenantId1, Arg.Any<CancellationToken>())
            .Returns(new SessionPolicy(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(60)));

        // Act
        var result = await _sut.RefreshTokenAsync(_userId, _tenantId1, DateTimeOffset.UtcNow.AddMinutes(-61));

        // Assert
        Assert.False(result.Success);
        Assert.Equal(401, result.StatusCode);
        Assert.Equal(ErrorCodes.ReauthRequired, result.ErrorCode);
        await _tokenService.DidNotReceive().GenerateTokenAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<IEnumerable<System.Security.Claims.Claim>?>());
    }

    [Fact]
    public async Task RefreshTokenAsync_SessionInsideCap_IssuesToken()
    {
        // Arrange
        SetupMemberships(new List<UserTenantDto> { new(Guid.NewGuid(), _userId, _tenantId1, "ext-1", MembershipStatus.Active) });

        // Act
        var result = await _sut.RefreshTokenAsync(_userId, _tenantId1, DateTimeOffset.UtcNow.AddMinutes(-100));

        // Assert
        Assert.True(result.Success);
    }

    // --- IssueTenantlessSessionAsync ---

    [Fact]
    public async Task IssueTenantlessSessionAsync_SessionPastSystemCap_ReturnsReauthRequired()
    {
        // Act
        var result = await _sut.IssueTenantlessSessionAsync(_userId, DateTimeOffset.UtcNow.AddMinutes(-481));

        // Assert
        Assert.False(result.Success);
        Assert.Equal(401, result.StatusCode);
        Assert.Equal(ErrorCodes.ReauthRequired, result.ErrorCode);
        await _tokenService.DidNotReceive().GenerateTenantlessTokenAsync(
            Arg.Any<Guid>(), Arg.Any<IEnumerable<System.Security.Claims.Claim>?>());
    }

    [Fact]
    public async Task IssueTenantlessSessionAsync_WithOriginalAuthTime_PreservesAuthTime()
    {
        // Arrange
        IEnumerable<System.Security.Claims.Claim>? captured = null;
        _tokenService.GenerateTenantlessTokenAsync(_userId, Arg.Do<IEnumerable<System.Security.Claims.Claim>?>(c => captured = c))
            .Returns("tenantless-token");

        // Act
        var result = await _sut.IssueTenantlessSessionAsync(_userId, _originalAuthTime);

        // Assert
        Assert.True(result.Success);
        Assert.Equal("tenantless-token", result.Data);
        var authTime = Assert.Single(captured!, c => c.Type == "auth_time");
        Assert.Equal(_originalAuthTime.ToUnixTimeSeconds().ToString(), authTime.Value);
    }

    [Fact]
    public async Task IssueTenantlessSessionAsync_NoOriginalAuthTime_SetsAuthTimeToNow()
    {
        // Arrange
        IEnumerable<System.Security.Claims.Claim>? captured = null;
        _tokenService.GenerateTenantlessTokenAsync(_userId, Arg.Do<IEnumerable<System.Security.Claims.Claim>?>(c => captured = c))
            .Returns("tenantless-token");
        var before = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // Act
        await _sut.IssueTenantlessSessionAsync(_userId);

        // Assert
        var authTime = long.Parse(Assert.Single(captured!, c => c.Type == "auth_time").Value);
        Assert.InRange(authTime, before, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
    }

    [Fact]
    public async Task IssueTenantlessSessionAsync_UserNotFound_ReturnsNotFound()
    {
        // Arrange
        _tokenService.GenerateTenantlessTokenAsync(_userId, Arg.Any<IEnumerable<System.Security.Claims.Claim>?>())
            .Returns((string?)null);

        // Act
        var result = await _sut.IssueTenantlessSessionAsync(_userId);

        // Assert
        Assert.False(result.Success);
        Assert.Equal(404, result.StatusCode);
    }

    // --- Helper methods ---

    private void SetupMemberships(List<UserTenantDto> memberships)
    {
        _userTenantRepository.GetAllMembershipsForUserAsync(_userId, Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<UserTenantDto>>.Ok(memberships));
    }

    private void SetupTenants(params TenantDto[] tenants)
    {
        _tenantRepository.GetByIdsBypassFilterAsync(Arg.Any<IEnumerable<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<TenantDto>>.Ok(tenants.ToList()));
    }
}
