using System.Collections.Concurrent;
using System.Security.Cryptography;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Abstractions;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// The default client key provider (GU-143): the private key is stored in the keys table as PKCS#8, encrypted with
/// <see cref="ISettingEncryptionProvider"/> (AES-GCM under the deployment's master key, as secret settings are). It
/// works everywhere (dev, on-prem, air-gapped); the cost is that the API holds the key in memory while signing. A
/// decrypted key is kept in memory per reference until the key is erased, so signing does not decrypt each time.
/// </summary>
public sealed class DatabaseClientKeyProvider : IClientKeyProvider, IDisposable
{
    /// <summary>The provider's name.</summary>
    public const string ProviderName = ClientKeySettingKeys.ProviderDefault;

    private readonly ISettingEncryptionProvider _encryption;
    private readonly ConcurrentDictionary<string, Lazy<AsymmetricAlgorithm>> _loaded = new(StringComparer.Ordinal);

    /// <summary>
    /// Initializes a new instance of <see cref="DatabaseClientKeyProvider"/>.
    /// </summary>
    public DatabaseClientKeyProvider(ISettingEncryptionProvider encryption)
    {
        _encryption = encryption;
    }

    /// <inheritdoc />
    public string Name => ProviderName;

    /// <inheritdoc />
    public Task<ProviderKey> CreateAsync(string algorithm, CancellationToken cancellationToken = default)
    {
        using var key = ClientKeyMaterial.Generate(algorithm);
        return Task.FromResult(Store(key, algorithm));
    }

    /// <inheritdoc />
    public Task<ProviderKey> ImportAsync(ReadOnlyMemory<byte> pkcs8, string algorithm, CancellationToken cancellationToken = default)
    {
        using var key = ClientKeyMaterial.Load(pkcs8.Span, algorithm);
        return Task.FromResult(Store(key, algorithm));
    }

    /// <inheritdoc />
    /// <exception cref="CryptographicException">The reference cannot be decrypted (the master key changed, G3) or is not a key.</exception>
    public Task<byte[]> SignAsync(string providerReference, string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        var key = _loaded.GetOrAdd(providerReference, reference => new Lazy<AsymmetricAlgorithm>(() => Decrypt(reference, algorithm)));
        try
        {
            return Task.FromResult(ClientKeyMaterial.Sign(key.Value, algorithm, data.Span));
        }
        catch (CryptographicException)
        {
            // Do not keep a failed load: a later call tries again (the master key may be fixed)
            _loaded.TryRemove(providerReference, out _);
            throw;
        }
    }

    /// <inheritdoc />
    public Task EraseAsync(string providerReference, ClientKeyOrigin origin, CancellationToken cancellationToken = default)
    {
        // The row's reference is set to null by the caller; here only the copy in memory goes
        if (_loaded.TryRemove(providerReference, out var key) && key.IsValueCreated)
        {
            key.Value.Dispose();
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var key in _loaded.Values.Where(k => k.IsValueCreated))
        {
            key.Value.Dispose();
        }

        _loaded.Clear();
    }

    private ProviderKey Store(AsymmetricAlgorithm key, string algorithm)
    {
        var pkcs8 = ClientKeyMaterial.ExportPkcs8(key);
        try
        {
            var reference = _encryption.Encrypt(Convert.ToBase64String(pkcs8));
            return new ProviderKey(reference, ClientKeyMaterial.PublicJwk(key, algorithm));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }

    private AsymmetricAlgorithm Decrypt(string reference, string algorithm)
    {
        byte[] pkcs8;
        try
        {
            pkcs8 = Convert.FromBase64String(_encryption.Decrypt(reference));
        }
        catch (Exception ex) when (ex is not CryptographicException and not OperationCanceledException)
        {
            // The encryption provider reports a wrong key or tampering as its own exception type
            throw new CryptographicException("The client key could not be decrypted.", ex);
        }

        try
        {
            return ClientKeyMaterial.Load(pkcs8, algorithm);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pkcs8);
        }
    }
}
