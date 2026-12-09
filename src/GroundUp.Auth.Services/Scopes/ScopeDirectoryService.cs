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

    public ScopeDirectoryService(
        ICurrentUser currentUser,
        IScopeLevelRegistry levels,
        IScopeChainService chains,
        IEnumerable<IScopeHierarchy> hierarchies,
        IMembershipRepository memberships,
        IPermissionService permissions,
        ICurrentScope currentScope)
    {
        _currentUser = currentUser;
        _levels = levels;
        _chains = chains;
        _hierarchies = ScopeChainService.SelectHierarchies(hierarchies);
        _memberships = memberships;
        _permissions = permissions;
        _currentScope = currentScope;
        _rightFinder = new ScopeRightFinder(permissions);
        _entryRule = new ScopeEntryRule(permissions, memberships);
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
            return OperationResult<PaginatedData<ScopeItemDto>>.Fail(childLevel.Message, childLevel.StatusCode, childLevel.ErrorCode);
        }

        var level = childLevel.Data;
        if (!_hierarchies.TryGetValue(level.Key, out var hierarchy))
        {
            return OperationResult<PaginatedData<ScopeItemDto>>.BadRequest($"The {level.Key} level's scopes cannot be listed.");
        }

        // Every child for someone who may manage below the parent; else the ones they are a member of
        if (await _rightFinder.FindAsync(userId, PermissionKeysAuth.ScopesManageBelow, parentChain, cancellationToken) is not null)
        {
            var page = await hierarchy.GetChildrenAsync(parentLevel.Key, parentScopeId, filter, cancellationToken);
            return OperationResult<PaginatedData<ScopeItemDto>>.Ok(new PaginatedData<ScopeItemDto>
            {
                Items = page.Items.Select(n => new ScopeItemDto(level.Key, n.ScopeId, n.Name)).ToList(),
                PageNumber = page.PageNumber,
                PageSize = page.PageSize,
                TotalRecords = page.TotalRecords
            });
        }

        return OperationResult<PaginatedData<ScopeItemDto>>.Ok(await MemberChildrenAsync(userId, level, parentScopeId, filter, cancellationToken));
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
                    new ScopeTreeNodeDto(node.LevelKey, node.Scope.ScopeId, node.Name, parentLevel?.Key, node.Parent?.ScopeId, canEnter),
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

    /// <summary>
    /// The children of <paramref name="parentScopeId"/> at <paramref name="level"/> where the user has an
    /// Active membership, by name, paged and searched in memory (a user has few).
    /// </summary>
    private async Task<PaginatedData<ScopeItemDto>> MemberChildrenAsync(
        Guid userId, ScopeLevelDto level, Guid parentScopeId, FilterParams filter, CancellationToken cancellationToken)
    {
        var memberships = await _memberships.GetForUserAsync(userId, level.Id, cancellationToken);
        var items = new List<ScopeItemDto>();
        foreach (var membership in (memberships.Data ?? []).Where(m => m.IsActive))
        {
            var chain = await _chains.GetChainAsync(new ScopeRef(level.Id, membership.ScopeId), cancellationToken);
            if (chain is { Nodes.Count: > 1 } && chain.Nodes[1].Scope.ScopeId == parentScopeId)
            {
                items.Add(new ScopeItemDto(level.Key, membership.ScopeId, chain.Scope.Name));
            }
        }

        var search = filter.SearchTerm?.Trim();
        var matching = items
            .Where(i => string.IsNullOrEmpty(search) || i.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var pageNumber = Math.Max(filter.PageNumber, 1);
        return new PaginatedData<ScopeItemDto>
        {
            Items = matching.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList(),
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalRecords = matching.Count
        };
    }
}
