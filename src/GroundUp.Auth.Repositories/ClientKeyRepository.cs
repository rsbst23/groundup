using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Repositories.Mappers;
using GroundUp.Core;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IClientKeyRepository"/> (GU-143). Database-agnostic: the one-per-purpose
/// rules are unique indexes, and their violations are recognized through <see cref="IUniqueConstraintDetector"/>.
/// </summary>
public sealed class ClientKeyRepository : IClientKeyRepository
{
    private readonly DbContext _context;
    private readonly IUniqueConstraintDetector _uniqueConstraints;

    /// <summary>
    /// Initializes a new instance of <see cref="ClientKeyRepository"/>.
    /// </summary>
    public ClientKeyRepository(DbContext context, IUniqueConstraintDetector uniqueConstraints)
    {
        _context = context;
        _uniqueConstraints = uniqueConstraints;
    }

    private IQueryable<ClientKey> Keys => _context.Set<ClientKey>().AsNoTracking();

    /// <inheritdoc />
    public async Task<StoredClientKeyDto?> GetActiveAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default)
        => await GetWithStatusAsync(purpose, ClientKeyStatus.Active, cancellationToken);

    /// <inheritdoc />
    public async Task<StoredClientKeyDto?> GetNewAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default)
        => await GetWithStatusAsync(purpose, ClientKeyStatus.New, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredClientKeyDto>> ListPublishedAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default)
    {
        var keys = await Keys
            .Where(k => k.Purpose == purpose && k.Status != ClientKeyStatus.Retired)
            .OrderBy(k => k.CreatedAt).ThenBy(k => k.Id)
            .ToListAsync(cancellationToken);
        return keys.Select(ClientKeyMapper.ToDto).ToList();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<StoredClientKeyDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        var keys = await Keys
            .OrderByDescending(k => k.CreatedAt).ThenByDescending(k => k.Id)
            .ToListAsync(cancellationToken);
        return keys.Select(ClientKeyMapper.ToDto).ToList();
    }

    /// <inheritdoc />
    public async Task<OperationResult<StoredClientKeyDto>> AddAsync(StoredClientKeyDto key, CancellationToken cancellationToken = default)
    {
        var entity = ClientKeyMapper.ToEntity(key);
        // The audit interceptor sets it in the app; the order of keys depends on it, so never leave it empty
        if (entity.CreatedAt == default)
        {
            entity.CreatedAt = DateTime.UtcNow;
        }

        _context.Set<ClientKey>().Add(entity);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (_uniqueConstraints.IsUniqueConstraintViolation(ex))
        {
            // Another instance saved a key with this status first, or the same key is already in use
            _context.Entry(entity).State = EntityState.Detached;
            return OperationResult<StoredClientKeyDto>.Fail(
                "A key with this status already exists for this purpose, or this key is already in use.", 409, ErrorCodes.Conflict);
        }

        return OperationResult<StoredClientKeyDto>.Ok(ClientKeyMapper.ToDto(entity), statusCode: 201);
    }

    private async Task<StoredClientKeyDto?> GetWithStatusAsync(ClientKeyPurpose purpose, ClientKeyStatus status, CancellationToken cancellationToken)
    {
        var key = await Keys.FirstOrDefaultAsync(k => k.Purpose == purpose && k.Status == status, cancellationToken);
        return key is null ? null : ClientKeyMapper.ToDto(key);
    }
}
