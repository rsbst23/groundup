using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Repositories.Mappers;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Repositories;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Repositories;

/// <summary>
/// Repository implementation for Permission entities. Extends BaseRepository with
/// custom lookup methods by permission key and module.
/// </summary>
public sealed class PermissionRepository : BaseRepository<Permission, PermissionDto>, IPermissionRepository
{
    /// <summary>
    /// Initializes a new instance of <see cref="PermissionRepository"/>.
    /// </summary>
    /// <param name="context">The EF Core database context.</param>
    /// <param name="catalog">The permission definitions, for the System-only keys.</param>
    public PermissionRepository(DbContext context, PermissionCatalog catalog)
        : base(context, AuthPermissionMapper.ToDto, AuthPermissionMapper.ToEntity)
    {
        _catalog = catalog;
    }

    private readonly PermissionCatalog _catalog;

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<PermissionDto>>> ListCatalogAsync(
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        var systemOnly = _catalog.SystemOnlyKeys.ToList();
        var options = new ListQueryOptions<Permission>
        {
            Fields = new ListFieldMap<Permission>()
                .Sort("name", p => p.Name)
                .SortAndFilter("key", p => p.Key)
                .SortAndFilter("module", p => p.Module)
                .SortAndFilter("resource", p => p.Resource)
                .SortAndFilter("accessLevel", p => p.AccessLevel)
                .Search(p => p.Name, p => p.Key, p => p.Description),
            DefaultOrder = q => q.OrderBy(p => p.Module).ThenBy(p => p.Resource).ThenBy(p => p.AccessLevel).ThenBy(p => p.Key),
            TieBreaker = p => p.Id
        };

        return await GetAllAsync(
            filterParams,
            q => q.Where(p => !systemOnly.Contains(p.Key)),
            p => new PermissionDto(
                p.Id, p.Key, p.Name, p.Description, p.Module, p.Resource, p.AccessLevel,
                p.Requires),
            options,
            cancellationToken);
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<string>>> ListModulesAsync(CancellationToken cancellationToken = default)
    {
        var systemOnly = _catalog.SystemOnlyKeys.ToList();
        var modules = await DbSet.AsNoTracking()
            .Where(p => !systemOnly.Contains(p.Key))
            .Select(p => p.Module)
            .Distinct()
            .OrderBy(m => m)
            .ToListAsync(cancellationToken);
        return OperationResult<List<string>>.Ok(modules);
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<string>>> ListResourcesAsync(string? module, CancellationToken cancellationToken = default)
    {
        var systemOnly = _catalog.SystemOnlyKeys.ToList();
        var query = DbSet.AsNoTracking().Where(p => !systemOnly.Contains(p.Key));
        if (!string.IsNullOrWhiteSpace(module))
        {
            query = query.Where(p => p.Module == module);
        }

        var resources = await query.Select(p => p.Resource).Distinct().OrderBy(r => r).ToListAsync(cancellationToken);
        return OperationResult<List<string>>.Ok(resources);
    }

    /// <inheritdoc />
    public async Task<OperationResult<PermissionDto>> GetByKeyAsync(
        string key,
        CancellationToken cancellationToken = default)
    {
        var entity = await DbSet.AsNoTracking()
            .FirstOrDefaultAsync(p => p.Key == key, cancellationToken);

        if (entity is null)
            return OperationResult<PermissionDto>.NotFound();

        return OperationResult<PermissionDto>.Ok(MapToDto(entity));
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<PermissionDto>>> GetByModuleAsync(
        string module,
        FilterParams filterParams,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Permission> query = DbSet.AsNoTracking()
            .Where(p => p.Module == module);

        // Apply filters and sorting
        query = ApplyFilterParams(query, filterParams);

        // Count after filtering, before paging
        var totalRecords = await query.CountAsync(cancellationToken);

        // Apply paging
        var items = await ApplyPaging(query, filterParams)
            .ToListAsync(cancellationToken);

        // Map to DTOs
        var dtos = items.Select(MapToDto).ToList();

        var paginatedData = new PaginatedData<PermissionDto>
        {
            Items = dtos,
            PageNumber = filterParams.PageNumber,
            PageSize = filterParams.PageSize,
            TotalRecords = totalRecords
        };

        return OperationResult<PaginatedData<PermissionDto>>.Ok(paginatedData);
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<PermissionDto>>> ListAllAsync(CancellationToken cancellationToken = default)
    {
        var entities = await DbSet.AsNoTracking()
            .OrderBy(p => p.Module)
            .ThenBy(p => p.Key)
            .ToListAsync(cancellationToken);

        return OperationResult<List<PermissionDto>>.Ok(entities.Select(MapToDto).ToList());
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<PermissionDto>>> GetByKeysAsync(
        IReadOnlyCollection<string> keys,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
        {
            return OperationResult<List<PermissionDto>>.Ok([]);
        }

        var entities = await DbSet.AsNoTracking()
            .Where(p => keys.Contains(p.Key))
            .OrderBy(p => p.Key)
            .ToListAsync(cancellationToken);

        return OperationResult<List<PermissionDto>>.Ok(entities.Select(MapToDto).ToList());
    }
}
