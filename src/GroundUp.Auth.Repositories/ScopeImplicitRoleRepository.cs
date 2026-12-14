using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Repositories;

/// <summary>
/// <see cref="IScopeImplicitRoleRepository"/> over EF Core (GU-116). Database-agnostic: a duplicate
/// row from two saves at once is recognized by <see cref="IUniqueConstraintDetector"/>.
/// </summary>
public sealed class ScopeImplicitRoleRepository : IScopeImplicitRoleRepository
{
    private readonly DbContext _context;
    private readonly IUniqueConstraintDetector _uniqueConstraints;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScopeImplicitRoleRepository"/> class.
    /// </summary>
    /// <param name="context">The auth database context.</param>
    /// <param name="uniqueConstraints">Recognizes unique index violations of the provider.</param>
    public ScopeImplicitRoleRepository(DbContext context, IUniqueConstraintDetector uniqueConstraints)
    {
        _context = context;
        _uniqueConstraints = uniqueConstraints;
    }

    private DbSet<ScopeImplicitRole> Rows => _context.Set<ScopeImplicitRole>();

    /// <inheritdoc />
    public async Task<ScopeImplicitRoleDto?> GetAsync(ScopeRef scope, CancellationToken cancellationToken = default)
    {
        var levelId = scope.LevelId;
        var scopeId = scope.ScopeId;
        return await Rows.AsNoTracking()
            .Where(r => r.LevelId == levelId && r.ScopeId == scopeId)
            .Select(r => new ScopeImplicitRoleDto(r.LevelId, r.ScopeId, r.ParentLevelId, r.ParentScopeId, r.RoleId))
            .FirstOrDefaultAsync(cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<ScopeImplicitRoleDto>> SetAsync(ScopeImplicitRoleDto row, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(row);
        var entity = await Rows.FirstOrDefaultAsync(r => r.LevelId == row.LevelId && r.ScopeId == row.ScopeId, cancellationToken);
        if (entity is null)
        {
            entity = new ScopeImplicitRole { LevelId = row.LevelId, ScopeId = row.ScopeId };
            Rows.Add(entity);
        }

        entity.ParentLevelId = row.ParentLevelId;
        entity.ParentScopeId = row.ParentScopeId;
        entity.RoleId = row.RoleId;
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (_uniqueConstraints.IsUniqueConstraintViolation(ex))
        {
            _context.ChangeTracker.Clear();
            return OperationResult<ScopeImplicitRoleDto>.Fail(
                "The scope's access was changed at the same time. Reload and try again.", 409, ErrorCodes.Conflict);
        }

        return OperationResult<ScopeImplicitRoleDto>.Ok(
            new ScopeImplicitRoleDto(entity.LevelId, entity.ScopeId, entity.ParentLevelId, entity.ParentScopeId, entity.RoleId));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<Guid>> GetScopeIdsUnderAsync(Guid parentScopeId, Guid levelId, CancellationToken cancellationToken = default)
        => await Rows.AsNoTracking()
            .Where(r => r.ParentScopeId == parentScopeId && r.LevelId == levelId)
            .Select(r => r.ScopeId)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task ClearAsync(ScopeRef scope, CancellationToken cancellationToken = default)
    {
        var levelId = scope.LevelId;
        var scopeId = scope.ScopeId;
        await Rows.Where(r => r.LevelId == levelId && r.ScopeId == scopeId).ExecuteDeleteAsync(cancellationToken);
    }
}
