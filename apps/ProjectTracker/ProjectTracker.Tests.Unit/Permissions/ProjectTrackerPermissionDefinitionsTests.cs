using FluentAssertions;
using GroundUp.Auth.Core.Permissions;
using ProjectTracker.Api.Entities;

namespace ProjectTracker.Tests.Unit.Permissions;

/// <summary>
/// Project Tracker's own permissions (GU-118). It declares none yet (GU-113 and GU-92 add them), so this
/// passes on an empty set; the day an <see cref="IPermissionDefinitionProvider"/> is added to the API
/// project, the build fails until its keys follow the convention and every definition has its texts.
/// </summary>
public sealed class ProjectTrackerPermissionDefinitionsTests
{
    [Fact]
    public void EveryProviderOfProjectTracker_FollowsTheConventionAndHasItsTexts()
    {
        var scan = PermissionProviderScanner.Scan([typeof(WorkspaceKeys).Assembly]);

        scan.Problems.Should().BeEmpty();
    }
}
