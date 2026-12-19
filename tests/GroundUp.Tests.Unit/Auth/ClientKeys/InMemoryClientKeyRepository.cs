using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core;
using GroundUp.Core.Results;

namespace GroundUp.Tests.Unit.Auth.ClientKeys;

/// <summary>
/// The keys table in memory, with the same rules as the Postgres indexes (one New and one Active per purpose, one key
/// in use per thumbprint) and the same conditional updates, so the rotation can be tested without a database. The
/// real races are tested against Postgres.
/// </summary>
internal sealed class InMemoryClientKeyRepository : IClientKeyRepository
{
    private readonly object _gate = new();
    private readonly List<StoredClientKeyDto> _rows = [];

    public IReadOnlyList<StoredClientKeyDto> All
    {
        get
        {
            lock (_gate)
            {
                return _rows.ToList();
            }
        }
    }

    public Task<StoredClientKeyDto?> GetActiveAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default)
        => Task.FromResult(Find(k => k.Purpose == purpose && k.Status == ClientKeyStatus.Active));

    public Task<StoredClientKeyDto?> GetNewAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default)
        => Task.FromResult(Find(k => k.Purpose == purpose && k.Status == ClientKeyStatus.New));

    public Task<IReadOnlyList<StoredClientKeyDto>> ListPublishedAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<StoredClientKeyDto>>(
                _rows.Where(k => k.Purpose == purpose && k.Status != ClientKeyStatus.Retired).OrderBy(k => k.CreatedAt).ToList());
        }
    }

    public Task<IReadOnlyList<StoredClientKeyDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            return Task.FromResult<IReadOnlyList<StoredClientKeyDto>>(_rows.OrderByDescending(k => k.CreatedAt).ToList());
        }
    }

    public Task<OperationResult<StoredClientKeyDto>> AddAsync(StoredClientKeyDto key, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var taken = (key.Status is ClientKeyStatus.New or ClientKeyStatus.Active
                    && _rows.Any(k => k.Purpose == key.Purpose && k.Status == key.Status))
                || (key.Status != ClientKeyStatus.Retired
                    && _rows.Any(k => k.Thumbprint == key.Thumbprint && k.Status != ClientKeyStatus.Retired));
            if (taken)
            {
                return Task.FromResult(OperationResult<StoredClientKeyDto>.Fail("taken", 409, ErrorCodes.Conflict));
            }

            // Strictly increasing times keep the order of a fast test
            var saved = key with { Id = Guid.NewGuid(), CreatedAt = DateTime.UtcNow.AddTicks(_rows.Count) };
            _rows.Add(saved);
            return Task.FromResult(OperationResult<StoredClientKeyDto>.Ok(saved, statusCode: 201));
        }
    }

    public Task<bool> MarkPublishedAsync(Guid id, DateTime at, CancellationToken cancellationToken = default)
        => Task.FromResult(Update(k => k.Id == id && k.Status == ClientKeyStatus.New && k.PublishedAt is null, k => k with { PublishedAt = at }));

    public Task<bool> ActivateAsync(Guid newId, ClientKeyPurpose purpose, DateTime at, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (Find(k => k.Id == newId && k.Status == ClientKeyStatus.New && k.PublishedAt is not null) is null)
            {
                return Task.FromResult(false);
            }

            Update(k => k.Purpose == purpose && k.Status == ClientKeyStatus.Active, k => k with { Status = ClientKeyStatus.Retiring, RetiringAt = at });
            return Task.FromResult(Update(k => k.Id == newId, k => k with { Status = ClientKeyStatus.Active, ActivatedAt = at }));
        }
    }

    public Task<bool> RetireAsync(Guid id, DateTime at, CancellationToken cancellationToken = default)
        => Task.FromResult(Update(
            k => k.Id == id && k.Status == ClientKeyStatus.Retiring,
            k => k with { Status = ClientKeyStatus.Retired, RetiredAt = at, ProviderReference = null }));

    public Task<bool> EraseAsync(Guid id, CancellationToken cancellationToken = default)
        => Task.FromResult(Update(
            k => k.Id == id && k.Status == ClientKeyStatus.Retiring && k.ProviderReference is not null,
            k => k with { ProviderReference = null }));

    public Task<bool> RetireActiveAsync(ClientKeyPurpose purpose, DateTime at, CancellationToken cancellationToken = default)
        => Task.FromResult(Update(
            k => k.Purpose == purpose && k.Status == ClientKeyStatus.Active,
            k => k with { Status = ClientKeyStatus.Retired, RetiredAt = at, ProviderReference = null }));

    public Task RecordVerificationAsync(Guid activeId, DateTime at, int targetsBehind, CancellationToken cancellationToken = default)
    {
        Update(k => k.Id == activeId && k.Status == ClientKeyStatus.Active, k => k with { LastVerifiedAt = at, TargetsBehind = targetsBehind });
        return Task.CompletedTask;
    }

    /// <summary>Changes a row directly, as a test setup (an older key, an imported one).</summary>
    public void Set(Guid id, Func<StoredClientKeyDto, StoredClientKeyDto> change) => Update(k => k.Id == id, change);

    private StoredClientKeyDto? Find(Func<StoredClientKeyDto, bool> match)
    {
        lock (_gate)
        {
            return _rows.FirstOrDefault(match);
        }
    }

    private bool Update(Func<StoredClientKeyDto, bool> match, Func<StoredClientKeyDto, StoredClientKeyDto> change)
    {
        lock (_gate)
        {
            var changed = false;
            for (var i = 0; i < _rows.Count; i++)
            {
                if (match(_rows[i]))
                {
                    _rows[i] = change(_rows[i]);
                    changed = true;
                }
            }

            return changed;
        }
    }
}
