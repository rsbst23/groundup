using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Data.Abstractions;

/// <summary>
/// The API's client keys (GU-143). The database enforces at most one New and one Active key per purpose, and one
/// key (by thumbprint) among those not Retired, so concurrent instances cannot create two.
/// </summary>
public interface IClientKeyRepository
{
    /// <summary>The Active key of <paramref name="purpose"/>, or null.</summary>
    Task<StoredClientKeyDto?> GetActiveAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default);

    /// <summary>The New key of <paramref name="purpose"/>, or null.</summary>
    Task<StoredClientKeyDto?> GetNewAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default);

    /// <summary>The published keys of <paramref name="purpose"/> (New, Active, Retiring), oldest first.</summary>
    Task<IReadOnlyList<StoredClientKeyDto>> ListPublishedAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default);

    /// <summary>Every key, Retired included, newest first.</summary>
    Task<IReadOnlyList<StoredClientKeyDto>> ListAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves a key (New, or Active for a purpose that has none). 201 with the saved key; 409 <c>CONFLICT</c> when the
    /// purpose already has a key with that status, or the same key is already in use.
    /// </summary>
    Task<OperationResult<StoredClientKeyDto>> AddAsync(StoredClientKeyDto key, CancellationToken cancellationToken = default);
}
