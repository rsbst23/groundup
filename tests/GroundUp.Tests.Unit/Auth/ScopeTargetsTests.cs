using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Unit.Auth.TestHelpers;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth;

/// <summary>
/// GU-105 task 10 (agreed with Rob): an operation targets the current scope, or a scope the caller
/// names at or below it; anything else, above or sideways, is 404.
/// </summary>
public sealed class ScopeTargetsTests
{
    private static readonly Guid ParentId = Guid.NewGuid();
    private static readonly Guid ChildId = Guid.NewGuid();
    private static readonly Guid SiblingId = Guid.NewGuid();

    private readonly ICurrentScope _currentScope = Substitute.For<ICurrentScope>();
    private readonly IScopeChainService _chains = ScopeStubs.Chains(new Dictionary<Guid, Guid> { [ChildId] = ParentId });
    private readonly IScopeLevelRegistry _levels = ScopeStubs.Registry();

    public ScopeTargetsTests()
    {
        _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns(PermissionServiceKit.Tenant(ParentId));
    }

    [Fact]
    public async Task Resolve_NoTarget_TheCurrentScope()
        => (await ResolveAsync(null)).Data!.Scope.Scope.Should().Be(PermissionServiceKit.Tenant(ParentId));

    [Fact]
    public async Task Resolve_ScopeBelowTheCurrentOne_ItsChain()
        => (await ResolveAsync(new ScopeTargetDto(ScopeLevelKeys.Tenant, ChildId))).Data!.Scope.Scope.ScopeId.Should().Be(ChildId);

    [Fact]
    public async Task Resolve_TheCurrentScopeNamed_ItsChain()
        => (await ResolveAsync(new ScopeTargetDto(ScopeLevelKeys.Tenant, ParentId))).Success.Should().BeTrue();

    [Theory]
    [MemberData(nameof(OutOfReach))]
    public async Task Resolve_AboveSidewaysOrUnknown_NotFound(string levelKey, Guid scopeId)
        => (await ResolveAsync(new ScopeTargetDto(levelKey, scopeId))).StatusCode.Should().Be(404);

    public static TheoryData<string, Guid> OutOfReach => new()
    {
        { ScopeLevelKeys.System, ScopeIds.System },
        { ScopeLevelKeys.Tenant, SiblingId },
        { "galaxy", ChildId },
        { "", ChildId },
        { ScopeLevelKeys.Tenant, Guid.Empty }
    };

    [Fact]
    public async Task Resolve_NoCurrentScope_NotFound()
    {
        _currentScope.GetAsync(Arg.Any<CancellationToken>()).Returns((ScopeRef?)null);

        (await ResolveAsync(null)).StatusCode.Should().Be(404);
    }

    private Task<GroundUp.Core.Results.OperationResult<ScopeChain>> ResolveAsync(ScopeTargetDto? target)
        => ScopeTargets.ResolveAsync(target, _currentScope, _chains, _levels);
}
