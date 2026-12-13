using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Entities.Settings;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Repositories.Mappers;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Repositories.Settings;

/// <summary>
/// <see cref="ISettingsRepository"/> over the application's DbContext. Database-agnostic: unique
/// violations are recognized through <see cref="IUniqueConstraintDetector"/>.
/// </summary>
public sealed class SettingsRepository : ISettingsRepository
{
    private readonly DbContext _context;
    private readonly IUniqueConstraintDetector _uniqueConstraintDetector;

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsRepository"/> class.
    /// </summary>
    /// <param name="context">The application's DbContext (contains the settings entities).</param>
    /// <param name="uniqueConstraintDetector">Recognizes unique-constraint violations from the provider.</param>
    public SettingsRepository(DbContext context, IUniqueConstraintDetector uniqueConstraintDetector)
    {
        _context = context;
        _uniqueConstraintDetector = uniqueConstraintDetector;
    }

    private DbSet<ScopeLevel> Levels => _context.Set<ScopeLevel>();
    private DbSet<SettingDefinition> Definitions => _context.Set<SettingDefinition>();
    private DbSet<SettingGroup> Groups => _context.Set<SettingGroup>();
    private DbSet<SettingValue> Values => _context.Set<SettingValue>();

    /// <summary>Definitions with the collections <see cref="SettingDefinitionDto"/> carries, read-only.</summary>
    private IQueryable<SettingDefinition> DefinitionsWithDetails => Definitions
        .AsNoTracking()
        .Include(d => d.AllowedLevels)
        .Include(d => d.Options)
        .AsSplitQuery();

    #region Levels

    /// <inheritdoc />
    public async Task<Guid?> GetLevelIdByKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        return await Levels
            .AsNoTracking()
            .Where(l => l.Key == key)
            .Select(l => (Guid?)l.Id)
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<string?> GetLevelKeyByIdAsync(Guid levelId, CancellationToken cancellationToken = default)
    {
        return await Levels
            .AsNoTracking()
            .Where(l => l.Id == levelId)
            .Select(l => l.Key)
            .FirstOrDefaultAsync(cancellationToken);
    }

    #endregion

    #region Definitions and groups

    /// <inheritdoc />
    public async Task<SettingDefinitionDto?> GetDefinitionByKeyAsync(string key, CancellationToken cancellationToken = default)
    {
        var definition = await DefinitionsWithDetails.FirstOrDefaultAsync(d => d.Key == key, cancellationToken);
        return definition is null ? null : SettingDefinitionMapper.ToDto(definition);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SettingDefinitionDto>> GetAllDefinitionsAsync(CancellationToken cancellationToken = default)
    {
        var definitions = await DefinitionsWithDetails.ToListAsync(cancellationToken);
        return definitions.Select(SettingDefinitionMapper.ToDto).ToList();
    }

    /// <inheritdoc />
    public async Task<SettingGroupDto?> GetGroupByKeyAsync(string groupKey, CancellationToken cancellationToken = default)
    {
        var group = await Groups.AsNoTracking().FirstOrDefaultAsync(g => g.Key == groupKey, cancellationToken);
        return group is null ? null : SettingGroupMapper.ToDto(group);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<SettingDefinitionDto>> GetDefinitionsByGroupAsync(
        Guid groupId, CancellationToken cancellationToken = default)
    {
        var definitions = await DefinitionsWithDetails
            .Where(d => d.GroupId == groupId)
            .ToListAsync(cancellationToken);
        return definitions.Select(SettingDefinitionMapper.ToDto).ToList();
    }

    /// <inheritdoc />
    public async Task<OperationResult<SettingDefinitionDto>> EnsureDefinitionAsync(
        EnsureSettingDefinitionRequest request, CancellationToken cancellationToken = default)
    {
        var existing = await GetDefinitionByKeyAsync(request.Key, cancellationToken);
        if (existing is not null)
        {
            return OperationResult<SettingDefinitionDto>.Ok(existing);
        }

        // One transaction for group + definition + level links
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            var group = await Groups.FirstOrDefaultAsync(g => g.Key == request.GroupKey, cancellationToken);
            if (group is null)
            {
                group = new SettingGroup
                {
                    Key = request.GroupKey,
                    DisplayName = request.GroupDisplayName,
                    DisplayOrder = 0
                };
                Groups.Add(group);
                await _context.SaveChangesAsync(cancellationToken);
            }

            // Resolve level ids from keys (keys are stored lower case)
            var levelKeys = request.AllowedLevelKeys
                .Select(k => k.ToLowerInvariant())
                .ToList();
            var levelIds = await Levels
                .AsNoTracking()
                .Where(l => levelKeys.Contains(l.Key))
                .Select(l => l.Id)
                .ToListAsync(cancellationToken);

            var definition = new SettingDefinition
            {
                Key = request.Key,
                DataType = request.DataType,
                DefaultValue = request.DefaultValue,
                DisplayName = request.DisplayName,
                Description = request.Description,
                Category = request.Category,
                GroupId = group.Id,
                RegexPattern = request.RegexPattern,
                ValidationMessage = request.ValidationMessage,
                IsRequired = request.IsRequired,
                IsSecret = request.IsSecret,
                IsEncrypted = request.IsEncrypted,
                MinValue = request.MinValue,
                MaxValue = request.MaxValue,
                IsVisible = true,
                IsReadOnly = false,
                AllowMultiple = false,
                DisplayOrder = 0
            };

            Definitions.Add(definition);
            await _context.SaveChangesAsync(cancellationToken);

            foreach (var levelId in levelIds)
            {
                _context.Set<SettingDefinitionLevel>().Add(new SettingDefinitionLevel
                {
                    SettingDefinitionId = definition.Id,
                    LevelId = levelId
                });
            }

            if (levelIds.Count > 0)
            {
                await _context.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (_uniqueConstraintDetector.IsUniqueConstraintViolation(ex))
        {
            // A concurrent caller created the group or definition first. Drop this attempt and
            // return the winner's definition.
            await transaction.RollbackAsync(cancellationToken);
            _context.ChangeTracker.Clear();
        }

        var result = await GetDefinitionByKeyAsync(request.Key, cancellationToken);
        return result is not null
            ? OperationResult<SettingDefinitionDto>.Ok(result)
            : OperationResult<SettingDefinitionDto>.Fail($"Failed to create setting definition '{request.Key}'", 500);
    }

    #endregion

    #region Values

    /// <inheritdoc />
    public async Task<IReadOnlyList<SettingValueDto>> GetValuesAsync(
        IReadOnlyCollection<Guid> definitionIds,
        IReadOnlyCollection<SettingScopeEntry> entries,
        CancellationToken cancellationToken = default)
    {
        if (definitionIds.Count == 0 || entries.Count == 0)
        {
            return [];
        }

        // Scope ids are GUIDs, so filtering by them already narrows the rows to the entries; the exact
        // (level, scope) pairs are matched in memory. One query whatever the number of entries.
        var scopeIds = entries.Select(e => e.ScopeId).Distinct().ToList();
        var values = await Values
            .AsNoTracking()
            .Where(v => definitionIds.Contains(v.SettingDefinitionId) && scopeIds.Contains(v.ScopeId))
            .ToListAsync(cancellationToken);

        var pairs = entries.ToHashSet();
        return values
            .Where(v => pairs.Contains(new SettingScopeEntry(v.LevelId, v.ScopeId)))
            .Select(SettingValueMapper.ToDto)
            .ToList();
    }

    /// <inheritdoc />
    public async Task<SettingValueDto?> DeleteValueAsync(
        Guid definitionId, Guid levelId, Guid scopeId, CancellationToken cancellationToken = default)
    {
        var value = await FindTrackedValueAsync(definitionId, levelId, scopeId, cancellationToken);
        if (value is null)
        {
            return null;
        }

        Values.Remove(value);
        await _context.SaveChangesAsync(cancellationToken);
        return SettingValueMapper.ToDto(value);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> DeleteValuesForScopeAsync(
        Guid levelId, Guid scopeId, CancellationToken cancellationToken = default)
    {
        var atScope = Values.Where(v => v.LevelId == levelId && v.ScopeId == scopeId);
        var keys = await atScope.Select(v => v.SettingDefinition.Key).Distinct().ToListAsync(cancellationToken);
        if (keys.Count > 0)
        {
            await atScope.ExecuteDeleteAsync(cancellationToken);
        }

        return keys;
    }

    /// <inheritdoc />
    public async Task<SettingValueChangeDto> UpsertValueAsync(
        Guid definitionId, Guid levelId, Guid scopeId, string? value, CancellationToken cancellationToken = default)
    {
        var entity = await FindTrackedValueAsync(definitionId, levelId, scopeId, cancellationToken);
        var inserted = entity is null;
        string? oldValue = null;

        if (entity is not null)
        {
            oldValue = entity.Value;
            entity.Value = value;
        }
        else
        {
            entity = new SettingValue
            {
                SettingDefinitionId = definitionId,
                LevelId = levelId,
                ScopeId = scopeId,
                Value = value
            };
            Values.Add(entity);
        }

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (inserted && _uniqueConstraintDetector.IsUniqueConstraintViolation(ex))
        {
            // A concurrent caller inserted the same value first: apply this write as an update of that row.
            _context.ChangeTracker.Clear();
            entity = await FindTrackedValueAsync(definitionId, levelId, scopeId, cancellationToken)
                ?? throw new InvalidOperationException(
                    "Setting value insert hit a unique constraint, but no existing value was found.", ex);
            oldValue = entity.Value;
            entity.Value = value;
            await _context.SaveChangesAsync(cancellationToken);
        }

        return new SettingValueChangeDto(SettingValueMapper.ToDto(entity), oldValue);
    }

    /// <inheritdoc />
    public async Task<SettingValueWithKeyDto?> FindValueAsync(Guid valueId, CancellationToken cancellationToken = default)
    {
        var value = await Values
            .AsNoTracking()
            .Include(v => v.SettingDefinition)
            .FirstOrDefaultAsync(v => v.Id == valueId, cancellationToken);

        return value is null
            ? null
            : new SettingValueWithKeyDto(SettingValueMapper.ToDto(value), value.SettingDefinition.Key);
    }

    /// <inheritdoc />
    public async Task<bool> DeleteValueByIdAsync(Guid valueId, CancellationToken cancellationToken = default)
    {
        var value = await Values.FirstOrDefaultAsync(v => v.Id == valueId, cancellationToken);
        if (value is null)
        {
            return false;
        }

        Values.Remove(value);
        await _context.SaveChangesAsync(cancellationToken);
        return true;
    }

    private Task<SettingValue?> FindTrackedValueAsync(
        Guid definitionId, Guid levelId, Guid scopeId, CancellationToken cancellationToken)
        => Values.FirstOrDefaultAsync(v =>
            v.SettingDefinitionId == definitionId &&
            v.LevelId == levelId &&
            v.ScopeId == scopeId,
            cancellationToken);

    #endregion
}
