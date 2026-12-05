using System.Security.Claims;
using FluentAssertions;
using GroundUp.Auth.Services.Identity;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Identity;

/// <summary>
/// Tests for <see cref="JwtCurrentScope"/>: the <c>scp</c> claim, else the tenant, else System (GU-105).
/// </summary>
public sealed class JwtCurrentScopeTests
{
    private static readonly ScopeLevelDto System = new(Guid.NewGuid(), "system", "System", null, null, false, false, 0);
    private static readonly ScopeLevelDto Tenant = new(Guid.NewGuid(), "tenant", "Tenant", null, System.Id, true, true, 1);
    private static readonly ScopeLevelDto Workspace = new(Guid.NewGuid(), "workspace", "Workspace", null, Tenant.Id, false, false, 2);

    private readonly ITenantContext _tenantContext = Substitute.For<ITenantContext>();
    private readonly IScopeLevelRegistry _levels = Substitute.For<IScopeLevelRegistry>();
    private readonly DefaultHttpContext _httpContext = new();
    private readonly Guid _tenantId = Guid.NewGuid();

    public JwtCurrentScopeTests()
    {
        _levels.GetAsync("system", Arg.Any<CancellationToken>()).Returns(System);
        _levels.GetAsync("tenant", Arg.Any<CancellationToken>()).Returns(Tenant);
        _levels.GetAsync("workspace", Arg.Any<CancellationToken>()).Returns(Workspace);
        _tenantContext.TenantId.Returns(_tenantId);
    }

    private JwtCurrentScope CreateSut(params Claim[] claims)
    {
        _httpContext.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestScheme"));
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(_httpContext);
        return new JwtCurrentScope(accessor, _tenantContext, _levels, NullLogger<JwtCurrentScope>.Instance);
    }

    [Fact]
    public async Task GetAsync_ScopeClaim_IsThatScope()
    {
        var workspaceId = Guid.NewGuid();

        var scope = await CreateSut(new Claim("scp", $"workspace:{workspaceId}")).GetAsync();

        scope.Should().Be(new ScopeRef(Workspace.Id, workspaceId));
    }

    [Fact]
    public async Task GetAsync_NoScopeClaim_IsTheTenant()
    {
        var scope = await CreateSut(new Claim("sub", Guid.NewGuid().ToString())).GetAsync();

        scope.Should().Be(new ScopeRef(Tenant.Id, _tenantId));
    }

    [Theory]
    [InlineData("workspace:not-a-guid")]
    [InlineData("nothing-here")]
    public async Task GetAsync_MalformedClaim_FallsBackToTheTenant(string value)
    {
        var scope = await CreateSut(new Claim("scp", value)).GetAsync();

        scope.Should().Be(new ScopeRef(Tenant.Id, _tenantId));
    }

    [Fact]
    public async Task GetAsync_UnknownLevel_FallsBackToTheTenant()
    {
        var scope = await CreateSut(new Claim("scp", $"galaxy:{Guid.NewGuid()}")).GetAsync();

        scope.Should().Be(new ScopeRef(Tenant.Id, _tenantId));
    }

    [Fact]
    public async Task GetAsync_NoRequest_FallsBackToSystemWithoutATenant()
    {
        _tenantContext.TenantId.Returns(Guid.Empty);
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns((HttpContext?)null);

        var scope = await new JwtCurrentScope(accessor, _tenantContext, _levels, NullLogger<JwtCurrentScope>.Instance).GetAsync();

        scope.Should().Be(new ScopeRef(System.Id, ScopeIds.System));
    }

    [Fact]
    public async Task GetAsync_UnauthenticatedPrincipalWithClaim_IgnoresTheClaim()
    {
        _httpContext.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("scp", $"workspace:{Guid.NewGuid()}")]));
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(_httpContext);

        var scope = await new JwtCurrentScope(accessor, _tenantContext, _levels, NullLogger<JwtCurrentScope>.Instance).GetAsync();

        scope.Should().Be(new ScopeRef(Tenant.Id, _tenantId));
    }
}
