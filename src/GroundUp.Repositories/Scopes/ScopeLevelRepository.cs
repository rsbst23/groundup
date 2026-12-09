using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Repositories.Mappers;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Repositories.Scopes;

/// <summary>
/// <see cref="IScopeLevelRepository"/> over the application's DbContext (the level table lives in the
/// application's database with the other framework tables).
/// </summary>
public sealed class ScopeLevelRepository : IScopeLevelRepository
{
    private readonly DbContext _context;
    private readonly IUniqueConstraintDetector _uniqueConstraintDetector;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScopeLevelRepository"/> class.
    /// </summary>
    /// <param name="context">The application's DbContext (contains <see cref="ScopeLevel"/>).</param>
    /// <param name="uniqueConstraintDetector">Recognizes unique-constraint violations from the provider.</param>
    public ScopeLevelRepository(DbContext context, IUniqueConstraintDetector uniqueConstraintDetector)
    {
        _context = context;
        _uniqueConstraintDetector = uniqueConstraintDetector;
    }

    private DbSet<ScopeLevel> Levels => _context.Set<ScopeLevel>();

    /// <inheritdoc />
    public async Task<IReadOnlyList<ScopeLevelDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var levels = await Levels
            .AsNoTracking()
            .OrderBy(l => l.DisplayOrder)
            .ThenBy(l => l.Key)
            .ToListAsync(cancellationToken);
        return levels.Select(ScopeLevelMapper.ToDto).ToList();
    }

    /// <inheritdoc />
    /// <remarks>
    /// When another instance inserts the same level at the same moment (unique key), this attempt is
    /// rolled back and the sync runs once more against the rows that instance created.
    /// </remarks>
    public async Task<ScopeLevelSyncResult> SyncAsync(
        IReadOnlyList<ScopeLevelDefinition> definitions, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(definitions);

        try
        {
            return await SyncOnceAsync(definitions, cancellationToken);
        }
        catch (DbUpdateException ex) when (_uniqueConstraintDetector.IsUniqueConstraintViolation(ex))
        {
            _context.ChangeTracker.Clear();
            return await SyncOnceAsync(definitions, cancellationToken);
        }
    }

    private async Task<ScopeLevelSyncResult> SyncOnceAsync(
        IReadOnlyList<ScopeLevelDefinition> definitions, CancellationToken cancellationToken)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        var existing = await Levels.ToListAsync(cancellationToken);
        var byKey = existing.ToDictionary(l => l.Key, StringComparer.Ordinal);
        var inserted = new List<string>();
        var updated = new List<string>();

        foreach (var definition in definitions)
        {
            Guid? parentId = definition.ParentKey is null
                ? null
                : byKey.TryGetValue(definition.ParentKey, out var parent)
                    ? parent.Id
                    : throw new InvalidOperationException(
                        $"Level '{definition.Key}' names the parent '{definition.ParentKey}', which is not synced before it.");

            if (!byKey.TryGetValue(definition.Key, out var level))
            {
                level = new ScopeLevel
                {
                    Key = definition.Key,
                    Name = definition.Name,
                    Description = definition.Description,
                    ParentLevelId = parentId,
                    InheritsRoles = definition.InheritsRoles,
                    AllowsNesting = definition.AllowsNesting,
                    MembershipRule = definition.MembershipRule,
                    DisplayOrder = definition.DisplayOrder,
                    CreatedAt = DateTime.UtcNow
                };
                Levels.Add(level);

                // Save now: a child registered next needs this level's id
                await _context.SaveChangesAsync(cancellationToken);
                byKey[level.Key] = level;
                inserted.Add(level.Key);
                continue;
            }

            if (level.Name != definition.Name
                || level.Description != definition.Description
                || level.ParentLevelId != parentId
                || level.InheritsRoles != definition.InheritsRoles
                || level.AllowsNesting != definition.AllowsNesting
                || level.MembershipRule != definition.MembershipRule
                || level.DisplayOrder != definition.DisplayOrder)
            {
                level.Name = definition.Name;
                level.Description = definition.Description;
                level.ParentLevelId = parentId;
                level.InheritsRoles = definition.InheritsRoles;
                level.AllowsNesting = definition.AllowsNesting;
                level.MembershipRule = definition.MembershipRule;
                level.DisplayOrder = definition.DisplayOrder;
                level.UpdatedAt = DateTime.UtcNow;
                updated.Add(level.Key);
            }
        }

        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var registered = definitions.Select(d => d.Key).ToHashSet(StringComparer.Ordinal);
        var unregistered = existing
            .Where(l => !registered.Contains(l.Key))
            .Select(l => l.Key)
            .Order(StringComparer.Ordinal)
            .ToList();

        return new ScopeLevelSyncResult(inserted, updated, unregistered);
    }
}
