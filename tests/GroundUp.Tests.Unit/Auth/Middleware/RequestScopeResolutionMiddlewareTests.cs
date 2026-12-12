using System.Security.Claims;
using FluentAssertions;
using GroundUp.Auth.Api.Middleware;
using GroundUp.Auth.Core;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Services.Identity;
using GroundUp.Core;
using GroundUp.Core.Scopes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Middleware;

/// <summary>GU-112 design §1.1 and §1.4: the token's defaults, and the scope a request names.</summary>
public sealed class RequestScopeResolutionMiddlewareTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid TokenTenant = Guid.NewGuid();
    private static readonly Guid OtherTenant = Guid.NewGuid();
    private static readonly ScopeRef Workspace = new(Guid.NewGuid(), Guid.NewGuid());

    private readonly IRequestScopeResolver _resolver = Substitute.For<IRequestScopeResolver>();

    [Fact]
    public async Task InvokeAsync_NoHeader_TheTokensTenant()
    {
        var (context, tenant, scope) = Create(tokenTenant: TokenTenant);

        var nextCalled = await RunAsync(context);

        nextCalled.Should().BeTrue();
        tenant.TenantId.Should().Be(TokenTenant);
        scope.Scope.Should().BeNull();
        await _resolver.DidNotReceiveWithAnyArgs().ResolveAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task InvokeAsync_SignedOut_HeaderIgnored()
    {
        var (context, tenant, _) = Create(authenticated: false, header: $"workspace:{Workspace.ScopeId}");

        (await RunAsync(context)).Should().BeTrue();
        tenant.TenantId.Should().Be(Guid.Empty);
        await _resolver.DidNotReceiveWithAnyArgs().ResolveAsync(default, default!, default!, default);
    }

    [Fact]
    public async Task InvokeAsync_HeaderAllowed_TheRequestRunsInItsScopeAndOrganization()
    {
        var (context, tenant, scope) = Create(tokenTenant: TokenTenant, header: $"workspace:{Workspace.ScopeId}");
        _resolver.ResolveAsync(UserId, $"workspace:{Workspace.ScopeId}", Arg.Any<RequestTokenFacts>(), Arg.Any<CancellationToken>())
            .Returns(RequestScopeResult.Ok(Workspace, OtherTenant));

        (await RunAsync(context)).Should().BeTrue();

        tenant.TenantId.Should().Be(OtherTenant);
        scope.Scope.Should().Be(Workspace);
        scope.LevelKey.Should().Be("workspace");
        await _resolver.Received(1).ResolveAsync(
            UserId, Arg.Any<string>(), Arg.Is<RequestTokenFacts>(t => t.TenantId == TokenTenant), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task InvokeAsync_HeaderRefused_StopsWithTheRefusal()
    {
        var (context, _, _) = Create(tokenTenant: TokenTenant, header: $"workspace:{Workspace.ScopeId}");
        _resolver.ResolveAsync(default, default!, default!, default).ReturnsForAnyArgs(
            RequestScopeResult.Refused(404, AuthErrorCodes.ScopeNotFound, "Scope not found."));

        var nextCalled = await RunAsync(context);

        nextCalled.Should().BeFalse();
        context.Response.StatusCode.Should().Be(404);
    }

    [Theory]
    [InlineData("POST", "/auth/logout", false)]
    [InlineData("POST", "/auth/set-scope", false)]
    [InlineData("POST", "/auth/refresh", false)]
    [InlineData("GET", "/auth/me", true)]
    [InlineData("GET", "/setup/status", false)]
    [InlineData("GET", "/api/members", true)]
    public void AppliesTo_EveryPathButAuthAndSetup_ExceptMe(string method, string path, bool expected)
    {
        var request = new DefaultHttpContext().Request;
        request.Method = method;
        request.Path = path;

        RequestScopeResolutionMiddleware.AppliesTo(request).Should().Be(expected);
    }

    [Fact]
    public async Task InvokeAsync_HeaderOnSignOut_Ignored()
    {
        var (context, tenant, _) = Create(tokenTenant: TokenTenant, header: $"workspace:{Workspace.ScopeId}", method: "POST", path: "/auth/logout");

        (await RunAsync(context)).Should().BeTrue();
        tenant.TenantId.Should().Be(TokenTenant);
        await _resolver.DidNotReceiveWithAnyArgs().ResolveAsync(default, default!, default!, default);
    }

    // ── Helpers ───────────────────────────────────────────────────

    private (DefaultHttpContext Context, TenantContext Tenant, RequestScope Scope) Create(
        bool authenticated = true, Guid? tokenTenant = null, string? header = null, string method = "GET", string path = "/api/members")
    {
        var tenant = new TenantContext();
        var scope = new RequestScope();
        var services = new ServiceCollection();
        services.AddSingleton(Options.Create(new AuthOptions()));
        services.AddSingleton(tenant);
        services.AddSingleton(scope);
        services.AddSingleton(_resolver);
        var context = new DefaultHttpContext { RequestServices = services.BuildServiceProvider() };
        context.Request.Method = method;
        context.Request.Path = path;
        if (header is not null)
        {
            context.Request.Headers[RequestScopeResolutionMiddleware.HeaderName] = header;
        }

        if (authenticated)
        {
            var claims = new List<Claim> { new("sub", UserId.ToString()), new("iat", "1700000000") };
            if (tokenTenant is { } tid)
            {
                claims.Add(new Claim("tid", tid.ToString()));
            }

            context.User = new ClaimsPrincipal(new ClaimsIdentity(claims, "GroundUp"));
        }

        return (context, tenant, scope);
    }

    private static async Task<bool> RunAsync(HttpContext context)
    {
        var called = false;
        var middleware = new RequestScopeResolutionMiddleware(
            _ => { called = true; return Task.CompletedTask; }, NullLogger<RequestScopeResolutionMiddleware>.Instance);
        await middleware.InvokeAsync(context);
        return called;
    }
}
