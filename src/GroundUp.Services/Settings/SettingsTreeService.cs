using GroundUp.Core;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;

namespace GroundUp.Services.Settings;

/// <summary>
/// Default <see cref="ISettingsTreeService"/> (GU-91 design §4). A chain costs the definition, the
/// chain (cached), one values query and a cached permission decision per node; a page of children
/// adds the hierarchy's page and one values query for it.
/// </summary>
public sealed class SettingsTreeService : ISettingsTreeService
{
    private const string ReadPermission = "settings.read";

    private readonly ISettingsRepository _repository;
    private readonly ISettingsAuthorizer _authorizer;
    private readonly ICurrentScope _currentScope;
    private readonly IScopeChainService _chains;
    private readonly IScopeLevelRegistry _levels;
    private readonly IReadOnlyDictionary<string, IScopeHierarchy> _hierarchies;
    private readonly ISettingsScopeBrowser _browser;
    private readonly ISettingEncryptionProvider? _encryptionProvider;
    private readonly ISecretResolver? _secretResolver;

    /// <summary>Initializes a new instance of the <see cref="SettingsTreeService"/> class.</summary>
    public SettingsTreeService(
        ISettingsRepository repository,
        ISettingsAuthorizer authorizer,
        ICurrentScope currentScope,
        IScopeChainService chains,
        IScopeLevelRegistry levels,
        IEnumerable<IScopeHierarchy> hierarchies,
        ISettingsScopeBrowser browser,
        ISettingEncryptionProvider? encryptionProvider = null,
        ISecretResolver? secretResolver = null)
    {
        _repository = repository;
        _authorizer = authorizer;
        _currentScope = currentScope;
        _chains = chains;
        _levels = levels;
        _hierarchies = hierarchies.GroupBy(h => h.LevelKey).ToDictionary(g => g.Key, g => g.Last());
        _browser = browser;
        _encryptionProvider = encryptionProvider;
        _secretResolver = secretResolver;
    }

    /// <inheritdoc />
    public async Task<OperationResult<SettingChainDto>> GetChainAsync(string key, CancellationToken cancellationToken = default)
    {
        if (await RequestChainAsync(cancellationToken) is not { } requestChain)
        {
            return OperationResult<SettingChainDto>.NotFound("Scope not found.");
        }

        if (!await _authorizer.CanReadAsync(requestChain.Scope.Scope, cancellationToken))
        {
            return Refused<SettingChainDto>();
        }

        var definition = await _repository.GetDefinitionByKeyAsync(key, cancellationToken);
        if (definition is null)
        {
            return OperationResult<SettingChainDto>.NotFound($"Setting '{key}' not found");
        }

        var levels = await _levels.GetAllAsync(cancellationToken);
        var values = await _repository.GetValuesAsync([definition.Id], Entries(requestChain.Nodes), cancellationToken);
        var nodes = new List<SettingNodeDto>();
        var effective = new Effective(definition.DefaultValue, null, null);
        foreach (var node in requestChain.Nodes.Reverse())
        {
            var isRequestScope = node == requestChain.Scope;
            var own = OwnValue(definition, values, node.Scope);
            effective = Next(effective, own, node);
            var canRead = isRequestScope || await _authorizer.CanReadAsync(node.Scope, cancellationToken);
            // Only the request's scope can be changed here: everything above it is read-only (§2.4)
            var canEdit = isRequestScope && Editable(definition, node.Scope) && await _authorizer.CanManageAsync(node.Scope, cancellationToken);
            nodes.Add(await NodeAsync(definition, node.Scope, node.LevelKey, node.Name, own, effective, canRead, canEdit, levels, cancellationToken));
        }

        return OperationResult<SettingChainDto>.Ok(new SettingChainDto(definition, nodes));
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<SettingNodeDto>>> GetChildrenAsync(
        string key, string parentLevelKey, Guid parentScopeId, string childLevelKey, FilterParams filter, bool overridesOnly,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var parentLevel = await _levels.GetAsync(parentLevelKey, cancellationToken);
        var parentChain = parentLevel is null ? null : await _chains.GetChainAsync(new ScopeRef(parentLevel.Id, parentScopeId), cancellationToken);
        var requestScope = await _currentScope.GetAsync(cancellationToken);

        // The parent must be the request's scope or below it (D1: the tree roots at the tab's scope)
        if (parentLevel is null || parentChain is null || requestScope is not { } request || parentChain.Nodes.All(n => n.Scope != request))
        {
            return OperationResult<PaginatedData<SettingNodeDto>>.NotFound("Scope not found.");
        }

        var parent = parentChain.Scope.Scope;
        if (!await _authorizer.CanReadAsync(parent, cancellationToken))
        {
            return Refused<PaginatedData<SettingNodeDto>>();
        }

        var levels = await _levels.GetAllAsync(cancellationToken);
        var childLevel = levels.FirstOrDefault(l => l.Key == childLevelKey);
        if (childLevel is null || !IsChildLevel(parentLevel, childLevel) || !_hierarchies.TryGetValue(childLevel.Key, out var hierarchy))
        {
            return OperationResult<PaginatedData<SettingNodeDto>>.BadRequest(
                $"The {childLevelKey} level does not sit under the {parentLevel.Key} level.");
        }

        var definition = await _repository.GetDefinitionByKeyAsync(key, cancellationToken);
        if (definition is null)
        {
            return OperationResult<PaginatedData<SettingNodeDto>>.NotFound($"Setting '{key}' not found");
        }

        var page = await ChildrenPageAsync(definition, parentLevel, parent, childLevel, hierarchy, filter, overridesOnly, cancellationToken);

        // The parent's effective value (its chain, one query), then the page's own values (one query)
        var parentValues = await _repository.GetValuesAsync([definition.Id], Entries(parentChain.Nodes), cancellationToken);
        var parentEffective = new Effective(definition.DefaultValue, null, null);
        foreach (var node in parentChain.Nodes.Reverse())
        {
            parentEffective = Next(parentEffective, OwnValue(definition, parentValues, node.Scope), node);
        }

        var children = page.Items.Select(n => new ScopeRef(childLevel.Id, n.ScopeId)).ToList();
        var childValues = await _repository.GetValuesAsync([definition.Id], children.Select(c => new SettingScopeEntry(c.LevelId, c.ScopeId)).ToList(), cancellationToken);
        var items = new List<SettingNodeDto>(page.Items.Count);
        foreach (var child in page.Items)
        {
            var scope = new ScopeRef(childLevel.Id, child.ScopeId);
            var own = OwnValue(definition, childValues, scope);
            var effective = Next(parentEffective, own, new ScopeNode(scope, childLevel.Key, child.Name, parent));
            var canRead = await _authorizer.CanReadAsync(scope, cancellationToken);
            var canEdit = Editable(definition, scope) && await _authorizer.CanManageAsync(scope, cancellationToken);
            items.Add(await NodeAsync(definition, scope, childLevel.Key, child.Name, own, effective, canRead, canEdit, levels, cancellationToken));
        }

        return OperationResult<PaginatedData<SettingNodeDto>>.Ok(new PaginatedData<SettingNodeDto>
        {
            Items = items,
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalRecords = page.TotalRecords
        });
    }

    /// <summary>
    /// The page of children: the hierarchy's page for someone who sees every child, else their own;
    /// with overrides only, the children with a row for the key (bounded by those rows).
    /// </summary>
    private async Task<PaginatedData<ScopeNodeInfo>> ChildrenPageAsync(
        SettingDefinitionDto definition, ScopeLevelDto parentLevel, ScopeRef parent, ScopeLevelDto childLevel,
        IScopeHierarchy hierarchy, FilterParams filter, bool overridesOnly, CancellationToken cancellationToken)
    {
        var seesAll = await _authorizer.SeesAllChildrenAsync(parent, cancellationToken);
        if (seesAll && !overridesOnly)
        {
            return await hierarchy.GetChildrenAsync(parentLevel.Key, parent.ScopeId, filter, cancellationToken: cancellationToken);
        }

        IEnumerable<ScopeNodeInfo> candidates = seesAll
            ? []
            : await _browser.ListMemberChildrenAsync(parent, parentLevel.Key, childLevel.Key, cancellationToken);
        if (overridesOnly)
        {
            var withValues = (await _repository.GetScopeIdsWithValuesAsync(definition.Id, childLevel.Id, cancellationToken)).ToHashSet();
            candidates = seesAll
                ? (await hierarchy.GetNodesAsync(withValues, cancellationToken))
                    .Where(n => n.ParentLevelKey == parentLevel.Key && n.ParentScopeId == parent.ScopeId)
                : candidates.Where(n => withValues.Contains(n.ScopeId));
        }

        var search = filter.SearchTerm?.Trim();
        var matching = candidates
            .Where(n => string.IsNullOrEmpty(search) || n.Name.Contains(search, StringComparison.OrdinalIgnoreCase))
            .OrderBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(n => n.ScopeId)
            .ToList();
        var pageSize = Math.Clamp(filter.PageSize, 1, 100);
        var pageNumber = Math.Max(filter.PageNumber, 1);
        return new PaginatedData<ScopeNodeInfo>
        {
            Items = matching.Skip((pageNumber - 1) * pageSize).Take(pageSize).ToList(),
            PageNumber = pageNumber,
            PageSize = pageSize,
            TotalRecords = matching.Count
        };
    }

    private async Task<ScopeChain?> RequestChainAsync(CancellationToken cancellationToken)
        => await _currentScope.GetAsync(cancellationToken) is { } scope
            ? await _chains.GetChainAsync(scope, cancellationToken)
            : null;

    private static List<SettingScopeEntry> Entries(IEnumerable<ScopeNode> nodes)
        => nodes.Select(n => new SettingScopeEntry(n.Scope.LevelId, n.Scope.ScopeId)).ToList();

    private static SettingValueDto? OwnValue(SettingDefinitionDto definition, IReadOnlyList<SettingValueDto> values, ScopeRef scope)
        => definition.AllowedLevelIds.Contains(scope.LevelId)
            ? values.FirstOrDefault(v => v.LevelId == scope.LevelId && v.ScopeId == scope.ScopeId && v.Value is not null)
            : null;

    /// <summary>The effective value at a node: its own value, else the one above it.</summary>
    private static Effective Next(Effective above, SettingValueDto? own, ScopeNode node)
        => own is null ? above : new Effective(own.Value, node.LevelKey, node.Scope.ScopeId);

    private static bool Editable(SettingDefinitionDto definition, ScopeRef scope)
        => !definition.IsReadOnly && definition.AllowedLevelIds.Contains(scope.LevelId);

    private static bool IsChildLevel(ScopeLevelDto parent, ScopeLevelDto child)
        => child.ParentLevelId == parent.Id || (child.Id == parent.Id && child.AllowsNesting);

    private async Task<SettingNodeDto> NodeAsync(
        SettingDefinitionDto definition, ScopeRef scope, string levelKey, string name, SettingValueDto? own, Effective effective,
        bool canRead, bool canEdit, IReadOnlyList<ScopeLevelDto> levels, CancellationToken cancellationToken)
    {
        var level = levels.FirstOrDefault(l => l.Id == scope.LevelId);
        var canHaveChildren = level is not null && levels.Any(l => IsChildLevel(level, l));
        return new SettingNodeDto(
            scope.LevelId,
            levelKey,
            scope.ScopeId,
            name,
            HasValue: own is not null,
            Value: canRead ? await SettingValueReader.ReadAsync(definition, own?.Value, _encryptionProvider, _secretResolver, cancellationToken) : null,
            ValueId: own?.Id,
            EffectiveValue: canRead ? await EffectiveValueAsync(definition, effective, cancellationToken) : null,
            effective.SourceLevelKey,
            effective.SourceScopeId,
            canRead,
            canEdit,
            LevelAllowed: definition.AllowedLevelIds.Contains(scope.LevelId),
            canHaveChildren);
    }

    /// <summary>A stored effective value is read like any value; the definition default is stored plain.</summary>
    private async Task<string?> EffectiveValueAsync(SettingDefinitionDto definition, Effective effective, CancellationToken cancellationToken)
    {
        if (effective.SourceLevelKey is not null)
        {
            return await SettingValueReader.ReadAsync(definition, effective.Value, _encryptionProvider, _secretResolver, cancellationToken);
        }

        return definition.IsSecret && effective.Value is not null ? SettingValueReader.SecretMask : effective.Value;
    }

    private static OperationResult<T> Refused<T>()
        => OperationResult<T>.Fail($"You need the permission {ReadPermission}.", 403, ErrorCodes.PermissionRequired, [ReadPermission]);

    private sealed record Effective(string? Value, string? SourceLevelKey, Guid? SourceScopeId);
}
