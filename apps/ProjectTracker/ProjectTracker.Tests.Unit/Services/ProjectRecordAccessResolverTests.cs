using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Services;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Scopes;
using GroundUp.Core.Security;
using NSubstitute;
using ProjectTracker.Api.Scopes;
using ProjectTracker.Api.Services;

namespace ProjectTracker.Tests.Unit.Services;

/// <summary>
/// <see cref="ProjectRecordAccessResolver"/> (GU-40): delegating in the organization adds the feature at a project, never
/// pair keys, and a scope failed closed stays so.
/// </summary>
public sealed class ProjectRecordAccessResolverTests
{
    private const string Key = "projects.issues.read";
    private static readonly ScopeLevelDto TenantLevel = new(Guid.NewGuid(), "tenant", "Tenant", null, null, true, true, 1);

    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly ScopeRef _project = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly ScopeRef _other = new(Guid.NewGuid(), Guid.NewGuid());
    private readonly IRecordAccessResolver _inner = Substitute.For<IRecordAccessResolver>();
    private readonly IPermissionService _permissions = Substitute.For<IPermissionService>();
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();

    public ProjectRecordAccessResolverTests()
    {
        _currentUser.UserId.Returns(_userId);
    }

    private ProjectRecordAccessResolver CreateSut()
    {
        var tenant = Substitute.For<ITenantContext>();
        tenant.TenantId.Returns(_tenantId);
        var levels = Substitute.For<IScopeLevelRegistry>();
        levels.GetAsync(ScopeLevelKeys.Tenant, Arg.Any<CancellationToken>()).Returns(TenantLevel);
        levels.GetAsync(ProjectScopeHierarchy.Key, Arg.Any<CancellationToken>()).Returns((ScopeLevelDto?)null);
        return new ProjectRecordAccessResolver(_inner, new ProjectAccess(_permissions, _currentUser, tenant, levels), new RecordAccessScope(), _currentUser);
    }

    private void GivenInner(params ScopeAccess[] scopes)
        => _inner.ResolveAsync(Key, Arg.Any<IReadOnlyCollection<ScopeRef>>(), Arg.Any<Guid?>(), Arg.Any<CancellationToken>())
            .Returns(new RecordAccess(scopes, [Guid.NewGuid()], []));

    private void GivenDelegate(Guid userId, bool may)
        => _permissions.HasPermissionAtScopeAsync(userId, PermissionKeysAuth.ScopesDelegate, new ScopeRef(TenantLevel.Id, _tenantId), Arg.Any<CancellationToken>())
            .Returns(may);

    [Fact]
    public async Task ResolveAsync_ADelegate_HoldsTheFeature_WithOnlyTheirOwnPairKeys()
    {
        var pair = Guid.NewGuid();
        GivenInner(new ScopeAccess(_project, false, [pair]));
        GivenDelegate(_userId, true);

        var access = await CreateSut().ResolveAsync(Key, [_project]);

        access.For(_project).FeatureHeld.Should().BeTrue();
        access.For(_project).PairKeys.Should().Equal(pair);
    }

    [Fact]
    public async Task ResolveAsync_SomeoneWhoMayNotDelegate_IsUnchanged()
    {
        GivenInner(new ScopeAccess(_project, false, []));
        GivenDelegate(_userId, false);

        var access = await CreateSut().ResolveAsync(Key, [_project]);

        access.For(_project).FeatureHeld.Should().BeFalse();
    }

    [Fact]
    public async Task ResolveAsync_AScopeFailedClosed_StaysClosed_ForADelegateToo()
    {
        GivenInner(ScopeAccess.Failed(_project), new ScopeAccess(_other, false, []));
        GivenDelegate(_userId, true);

        var access = await CreateSut().ResolveAsync(Key, [_project, _other]);

        access.For(_project).FeatureHeld.Should().BeFalse();
        access.For(_other).FeatureHeld.Should().BeTrue();
    }

    [Fact]
    public async Task ResolveAsync_ForAGivenPerson_AsksAboutThatPerson()
    {
        var carl = Guid.NewGuid();
        GivenInner(new ScopeAccess(_project, false, []));
        GivenDelegate(_userId, true);
        GivenDelegate(carl, false);

        var access = await CreateSut().ResolveAsync(Key, [_project], carl);

        access.For(_project).FeatureHeld.Should().BeFalse("Carl may not delegate, whoever asks");
    }
}
