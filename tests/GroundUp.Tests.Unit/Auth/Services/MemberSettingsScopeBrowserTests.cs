using FluentAssertions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services.Scopes;
using GroundUp.Auth.Services.Settings;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// <see cref="MemberSettingsScopeBrowser"/> (GU-116 walkthrough): one page of the children a caller
/// may open per call, asked of the scope directory once, with the tree's paging and overrides.
/// </summary>
public sealed class MemberSettingsScopeBrowserTests
{
    private static readonly Guid TenantId = Guid.NewGuid();
    private static readonly ScopeRef Parent = new(Guid.NewGuid(), TenantId);

    private readonly IScopeDirectoryService _directory = Substitute.For<IScopeDirectoryService>();

    [Fact]
    public async Task ListMemberChildrenAsync_OnePage_AskedOnceWithTheFilterAndTheIds()
    {
        var team = Guid.NewGuid();
        var filter = new FilterParams { PageNumber = 3, PageSize = 25, SearchTerm = "Case" };
        Guid[] only = [team, Guid.NewGuid()];
        _directory.ListChildrenAsync("tenant", TenantId, "team", filter, only, Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<ScopeItemDto>>.Ok(new PaginatedData<ScopeItemDto>
            {
                Items = [new ScopeItemDto("team", team, "Case 1")],
                PageNumber = 3,
                PageSize = 25,
                TotalRecords = 51
            }));

        var page = await new MemberSettingsScopeBrowser(_directory).ListMemberChildrenAsync(Parent, "tenant", "team", filter, only);

        page.Items.Should().Equal(new ScopeNodeInfo(team, "Case 1", "tenant", TenantId));
        page.PageNumber.Should().Be(3);
        page.PageSize.Should().Be(25);
        page.TotalRecords.Should().Be(51);
        await _directory.ReceivedWithAnyArgs(1).ListChildrenAsync(default!, default, default, default!, default, default);
    }

    [Fact]
    public async Task ListMemberChildrenAsync_DirectoryRefuses_EmptyPage()
    {
        var filter = new FilterParams { PageSize = 25 };
        _directory.ListChildrenAsync("tenant", TenantId, "team", filter, null, Arg.Any<CancellationToken>())
            .Returns(OperationResult<PaginatedData<ScopeItemDto>>.NotFound("Scope not found."));

        var page = await new MemberSettingsScopeBrowser(_directory).ListMemberChildrenAsync(Parent, "tenant", "team", filter);

        page.Items.Should().BeEmpty();
        page.TotalRecords.Should().Be(0);
    }
}
