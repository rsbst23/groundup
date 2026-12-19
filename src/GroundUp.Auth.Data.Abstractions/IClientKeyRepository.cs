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

    /// <summary>Records that every client carries the New key <paramref name="id"/>. False when it is no longer New or already marked.</summary>
    Task<bool> MarkPublishedAsync(Guid id, DateTime at, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes the published New key <paramref name="newId"/> Active and the purpose's Active key Retiring. Run it in a
    /// transaction (<c>IUnitOfWork</c>): the old key changes first, as the unique index requires. False when another
    /// instance already did it (the New key is no longer New and published), and nothing changes.
    /// </summary>
    Task<bool> ActivateAsync(Guid newId, ClientKeyPurpose purpose, DateTime at, CancellationToken cancellationToken = default);

    /// <summary>Retiring → Retired, erasing the provider's reference. False when it is not Retiring.</summary>
    Task<bool> RetireAsync(Guid id, DateTime at, CancellationToken cancellationToken = default);

    /// <summary>
    /// Erases the provider's reference of a Retiring key that stays published (the provisioning client's, which only
    /// the setup wizard can update, G10). False when it is not Retiring or already erased.
    /// </summary>
    Task<bool> EraseAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>
    /// Active → Retired at once, erasing the provider's reference, for an Active key that cannot sign any more (its
    /// encryption key changed or its provider is gone, G3), so a new one can take its place. False when there is none.
    /// </summary>
    Task<bool> RetireActiveAsync(ClientKeyPurpose purpose, DateTime at, CancellationToken cancellationToken = default);

    /// <summary>On the Active key <paramref name="activeId"/>: the time of a check of every client and how many were behind.</summary>
    Task RecordVerificationAsync(Guid activeId, DateTime at, int targetsBehind, CancellationToken cancellationToken = default);
}
