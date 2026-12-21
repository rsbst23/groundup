using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Services.Scopes;

namespace GroundUp.Auth.Services.Scopes;

/// <summary>Default <see cref="IScopeDirectoryService"/> (GU-105 task 10).</summary>
internal sealed class ScopeDirectoryService : IScopeDirectoryService
{
    private readonly ICurrentUser _currentUser;
    private readonly IScopeLevelRegistry _levels;
    private readonly IScopeChainService _chains;
    private readonly IReadOnlyDictionary<string, IScopeHierarchy> _hierarchies;
    private readonly IMembershipRepository _memberships;
    private readonly IPermissionService _permissions;
    private readonly ICurrentScope _currentScope;
    private readonly ScopeRightFinder _rightFinder;
    private readonly ScopeEntryRule _entryRule;
    private readonly OpenableChildren _children;
    private readonly HostResolvedTenant? _host;

    public ScopeDirectoryService(
        ICurrentUser currentUser,
        IScopeLevelRegistry levels,
        IScopeChainService chains,
        IEnumerable<IScopeHierarchy> hierarchies,
        IMembershipRepository memberships,
        IPermissionService permissions,
        ICurrentScope currentScope,
        OpenableChildren? openableChildren = null,
        HostResolvedTenant? host = null)
    {
        _host = host;
        _currentUser = currentUser;
        _levels = levels;
        _chains = chains;
        _hierarchies = ScopeChainService.SelectHierarchies(hierarchies);
        _memberships = memberships;
        _permissions = permissions;
        _currentScope = currentScope;
        _rightFinder = new ScopeRightFinder(permissions);
        _entryRule = new ScopeEntryRule(permissions, memberships);
        _children = openableChildren ?? new OpenableChildren(memberships, null, null);
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<ScopeLevelDto>>> ListLevelsAsync(CancellationToken cancellationToken = default)
    {
        if (_currentUser.UserId == Guid.Empty)
        {
            return OperationResult<IReadOnlyList<ScopeLevelDto>>.Unauthorized();
        }

        var levels = await _levels.GetAllAsync(cancellationToken);
        return OperationResult<IReadOnlyList<ScopeLevelDto>>.Ok(levels.OrderBy(l => l.DisplayOrder).ThenBy(l => l.Key, StringComparer.Ordinal).ToList());
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<ScopeItemDto>>> ListChildrenAsync(
        string parentLevelKey,
        Guid parentScopeId,
        string? childLevelKey,
        FilterParams filter,
        IReadOnlyCollection<Guid>? onlyScopeIds = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.Unauthorized();
        }

        var parentLevel = string.IsNullOrWhiteSpace(parentLevelKey) ? null : await _levels.GetAsync(parentLevelKey.Trim(), cancellationToken);
        var parentChain = parentLevel is null || parentScopeId == Guid.Empty
            ? null
            : await _chains.GetChainAsync(new ScopeRef(parentLevel.Id, parentScopeId), cancellationToken);
        if (parentLevel is null || parentChain is null)
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.NotFound("Scope not found.");
        }

        var childLevel = await ChildLevelAsync(parentLevel, childLevelKey, cancellationToken);
        if (!childLevel.Success || childLevel.Data is null)
        {
            return childLevel.AsFailure<PaginatedData<ScopeItemDto>>();
        }

        var level = childLevel.Data;
        if (!_hierarchies.TryGetValue(level.Key, out var hierarchy))
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.BadRequest($"The {level.Key} level's scopes cannot be listed.");
        }

        // Every child for someone who may manage below the parent; else the ones they may open (GU-116)
        if (await _rightFinder.FindAsync(userId, PermissionKeysAuth.ScopesDelegate, parentChain, cancellationToken) is not null)
        {
            var page = onlyScopeIds is { Count: 0 }
                ? ScopeNodePages.Empty(filter)
                : await hierarchy.GetChildrenAsync(parentLevel.Key, parentScopeId, filter, onlyScopeIds, cancellationToken);
            return OperationResult<PaginatedData<ScopeItemDto>>.Ok(new PaginatedData<ScopeItemDto>
            {
                Items = page.Items.Select(n => new ScopeItemDto(level.Key, n.ScopeId, n.Name, n.Key, n.Tags)).ToList(),
                PageNumber = page.PageNumber,
                PageSize = page.PageSize,
                TotalRecords = page.TotalRecords
            });
        }

        return OperationResult<PaginatedData<ScopeItemDto>>.Ok(await _children.ListAsync(userId, level, parentChain, hierarchy, filter, onlyScopeIds, cancellationToken));
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<ScopeTreeNodeDto>>> GetTreeAsync(CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult<IReadOnlyList<ScopeTreeNodeDto>>.Unauthorized();
        }

        var anchors = new List<ScopeRef>();
        if (await _currentScope.GetAsync(cancellationToken) is { } current)
        {
            anchors.Add(current);
        }

        if (await _permissions.IsSystemAdminAsync(userId, cancellationToken))
        {
            // Everything opens from System, a branch at a time
            if (await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken) is { } system)
            {
                anchors.Add(new ScopeRef(system.Id, ScopeIds.System));
            }
        }
        else
        {
            var memberships = await _memberships.GetForUserAsync(userId, cancellationToken: cancellationToken);
            anchors.AddRange((memberships.Data ?? []).Where(m => m.IsActive).Select(m => new ScopeRef(m.LevelId, m.ScopeId)));
        }

        var tree = new TreeBuilder(this, userId);
        foreach (var anchor in anchors.Distinct())
        {
            if (await _chains.GetChainAsync(anchor, cancellationToken) is { } chain)
            {
                await tree.AddAsync(chain, cancellationToken);
            }
        }

        return OperationResult<IReadOnlyList<ScopeTreeNodeDto>>.Ok(tree.Nodes());
    }

    /// <inheritdoc />
    public async Task<OperationResult<IReadOnlyList<ScopeTreeNodeDto>>> SearchAsync(string? term, CancellationToken cancellationToken = default)
    {
        const int maxMatches = 20;
        const int perLevel = 50;
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult<IReadOnlyList<ScopeTreeNodeDto>>.Unauthorized();
        }

        var text = term?.Trim() ?? string.Empty;
        if (text.Length < 2)
        {
            return OperationResult<IReadOnlyList<ScopeTreeNodeDto>>.BadRequest("Type at least 2 characters to search.");
        }

        // Each level's matches, kept when the caller may enter them; a level's first 50 by name are read
        var tree = new TreeBuilder(this, userId);
        var found = 0;
        foreach (var level in (await _levels.GetAllAsync(cancellationToken)).OrderBy(l => l.DisplayOrder))
        {
            if (!_hierarchies.TryGetValue(level.Key, out var hierarchy))
            {
                continue;
            }

            foreach (var match in await hierarchy.SearchAsync(text, perLevel, cancellationToken))
            {
                if (found == maxMatches)
                {
                    break;
                }

                var chain = await _chains.GetChainAsync(new ScopeRef(level.Id, match.ScopeId), cancellationToken);
                if (chain is not null && await _entryRule.CanEnterAsync(userId, chain, cancellationToken))
                {
                    await tree.AddAsync(chain, cancellationToken);
                    found++;
                }
            }
        }

        return OperationResult<IReadOnlyList<ScopeTreeNodeDto>>.Ok(tree.Nodes());
    }

    /// <inheritdoc />
    public async Task<OperationResult<ResolvedScopeDto>> ResolveAsync(
        string? tenantSlug, string? levelKey, string? key, CancellationToken cancellationToken = default)
    {
        var userId = _currentUser.UserId;
        if (userId == Guid.Empty)
        {
            return OperationResult<ResolvedScopeDto>.Unauthorized();
        }

        var slug = Blank(tenantSlug);
        var level = Blank(levelKey);
        var scopeKey = Blank(key);

        // System has no key; only a System Admin may open it
        if (level == ScopeLevelKeys.System)
        {
            if (slug is not null || scopeKey is not null)
            {
                return OperationResult<ResolvedScopeDto>.BadRequest("System is resolved without an organization or a key.");
            }

            return await _levels.GetAsync(ScopeLevelKeys.System, cancellationToken) is { } systemLevel
                && await _permissions.IsSystemAdminAsync(userId, cancellationToken)
                && await _chains.GetChainAsync(new ScopeRef(systemLevel.Id, ScopeIds.System), cancellationToken) is { } systemChain
                ? OperationResult<ResolvedScopeDto>.Ok(ToResolved(systemChain))
                : NotResolved();
        }

        if ((level is null) != (scopeKey is null))
        {
            return OperationResult<ResolvedScopeDto>.BadRequest("Give both level and key, or neither.");
        }

        var tenantLevel = await _levels.GetAsync(ScopeLevelKeys.Tenant, cancellationToken);
        if (tenantLevel is null || !_hierarchies.TryGetValue(ScopeLevelKeys.Tenant, out var tenants))
        {
            return NotResolved();
        }

        // The organization: by slug, else the host's
        Guid organizationId;
        if (slug is not null)
        {
            if (await tenants.FindByKeyAsync(ScopeLevelKeys.System, ScopeIds.System, slug, cancellationToken) is not { } found)
            {
                return NotResolved();
            }

            organizationId = found.ScopeId;
        }
        else if (_host?.Tenant is { } hostTenant)
        {
            organizationId = hostTenant.Id;
        }
        else
        {
            return OperationResult<ResolvedScopeDto>.Fail(
                "Name an organization: this address's host does not.", 400, AuthErrorCodes.TenantRequired);
        }

        // The child at a level under Tenant, by its key
        var target = new ScopeRef(tenantLevel.Id, organizationId);
        if (level is not null)
        {
            var childLevel = await _levels.GetAsync(level, cancellationToken);
            if (childLevel is null || childLevel.ParentLevelId != tenantLevel.Id || childLevel.Id == tenantLevel.Id)
            {
                return OperationResult<ResolvedScopeDto>.Fail(
                    $"The {level} level is not directly under the organization.", 400, AuthErrorCodes.LevelNotUnderTenant);
            }

            if (!_hierarchies.TryGetValue(childLevel.Key, out var children)
                || await children.FindByKeyAsync(ScopeLevelKeys.Tenant, organizationId, scopeKey!, cancellationToken) is not { } child)
            {
                return NotResolved();
            }

            target = new ScopeRef(childLevel.Id, child.ScopeId);
        }

        var chain = await _chains.GetChainAsync(target, cancellationToken);
        if (chain is null
            || !ServedByThisHost(chain)
            || !await _entryRule.CanEnterAsync(userId, chain, cancellationToken))
        {
            return NotResolved();
        }

        return OperationResult<ResolvedScopeDto>.Ok(ToResolved(chain));
    }

    /// <summary>On an organization's host, only that organization and the scopes under it (design §12, G1).</summary>
    private bool ServedByThisHost(ScopeChain chain)
        => _host?.Tenant is not { } hostTenant
            || chain.Nodes.Any(n => n.LevelKey == ScopeLevelKeys.Tenant && n.Scope.ScopeId == hostTenant.Id);

    private static ResolvedScopeDto ToResolved(ScopeChain chain)
        => new(
            Item(chain.Scope),
            chain.Nodes.Skip(1).Select(Item).ToList());

    private static ScopeItemDto Item(ScopeNode node) => new(node.LevelKey, node.Scope.ScopeId, node.Name, node.Key, node.Tags);

    // The same answer for "does not exist" and "may not enter": an address does not reveal a private scope
    private static OperationResult<ResolvedScopeDto> NotResolved() => OperationResult<ResolvedScopeDto>.NotFound("Not found");

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// Collects chains into tree nodes, once per scope, with whether the caller may enter each (asked
    /// once per scope; the permission checks behind it are cached).
    /// </summary>
    private sealed class TreeBuilder(ScopeDirectoryService directory, Guid userId)
    {
        private readonly Dictionary<ScopeRef, (ScopeTreeNodeDto Node, int Depth)> _nodes = [];

        public async Task AddAsync(ScopeChain chain, CancellationToken cancellationToken)
        {
            for (var i = chain.Nodes.Count - 1; i >= 0; i--)
            {
                var node = chain.Nodes[i];
                if (_nodes.ContainsKey(node.Scope))
                {
                    continue;
                }

                var parentLevel = node.Parent is { } parent ? await directory._levels.GetAsync(parent.LevelId, cancellationToken) : null;
                var canEnter = await directory._entryRule.CanEnterAsync(userId, new ScopeChain(chain.Nodes.Skip(i).ToList()), cancellationToken);
                _nodes[node.Scope] = (
                    new ScopeTreeNodeDto(node.LevelKey, node.Scope.ScopeId, node.Name, parentLevel?.Key, node.Parent?.ScopeId, canEnter, node.Key),
                    chain.Nodes.Count - 1 - i);
            }
        }

        public IReadOnlyList<ScopeTreeNodeDto> Nodes()
            => _nodes.Values
                .OrderBy(n => n.Depth)
                .ThenBy(n => n.Node.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(n => n.Node.ScopeId)
                .Select(n => n.Node)
                .ToList();
    }

    /// <summary>
    /// The children's level: the one named (a level under the parent's, or the parent's own when it
    /// nests), or the only candidate when none is named.
    /// </summary>
    private async Task<OperationResult<ScopeLevelDto>> ChildLevelAsync(ScopeLevelDto parent, string? childLevelKey, CancellationToken cancellationToken)
    {
        var all = await _levels.GetAllAsync(cancellationToken);
        var candidates = all.Where(l => l.ParentLevelId == parent.Id || (l.Id == parent.Id && l.AllowsNesting)).ToList();
        if (!string.IsNullOrWhiteSpace(childLevelKey))
        {
            var named = candidates.FirstOrDefault(l => l.Key == childLevelKey.Trim());
            return named is null
                ? OperationResult<ScopeLevelDto>.BadRequest($"The {childLevelKey.Trim()} level is not under the {parent.Key} level.")
                : OperationResult<ScopeLevelDto>.Ok(named);
        }

        return candidates.Count switch
        {
            1 => OperationResult<ScopeLevelDto>.Ok(candidates[0]),
            0 => OperationResult<ScopeLevelDto>.BadRequest($"No level sits under the {parent.Key} level."),
            _ => OperationResult<ScopeLevelDto>.BadRequest(
                $"Several levels sit under the {parent.Key} level; name one with ?level= ({string.Join(", ", candidates.Select(c => c.Key))}).")
        };
    }

}
