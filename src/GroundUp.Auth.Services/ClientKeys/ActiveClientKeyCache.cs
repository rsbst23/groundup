using System.Collections.Concurrent;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// The Active client key of each purpose, per instance (GU-143 design §5): reloaded from the database every
/// <see cref="AuthOptions.ClientKeyReloadSeconds"/>, or at once after <see cref="Invalidate"/> (a call refused because
/// another instance just rotated). "No key" is cached too, so a deployment before setup does not query each time.
/// </summary>
internal sealed class ActiveClientKeyCache
{
    private readonly IServiceScopeFactory _scopes;
    private readonly IOptionsMonitor<AuthOptions> _options;
    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<ClientKeyPurpose, Entry> _entries = new();
    private readonly SemaphoreSlim _reload = new(1, 1);

    private sealed record Entry(StoredClientKeyDto? Key, DateTimeOffset LoadedAt);

    /// <summary>
    /// Initializes a new instance of <see cref="ActiveClientKeyCache"/>.
    /// </summary>
    public ActiveClientKeyCache(IServiceScopeFactory scopes, IOptionsMonitor<AuthOptions> options, TimeProvider clock)
    {
        _scopes = scopes;
        _options = options;
        _clock = clock;
    }

    /// <summary>The Active key of <paramref name="purpose"/>, or null when there is none.</summary>
    public async Task<StoredClientKeyDto?> GetActiveAsync(ClientKeyPurpose purpose, CancellationToken cancellationToken = default)
    {
        if (TryGetFresh(purpose, out var cached))
        {
            return cached;
        }

        await _reload.WaitAsync(cancellationToken);
        try
        {
            // Another caller may have reloaded while this one waited
            if (TryGetFresh(purpose, out cached))
            {
                return cached;
            }

            using var scope = _scopes.CreateScope();
            var key = await scope.ServiceProvider.GetRequiredService<IClientKeyRepository>().GetActiveAsync(purpose, cancellationToken);
            _entries[purpose] = new Entry(key, _clock.GetUtcNow());
            return key;
        }
        finally
        {
            _reload.Release();
        }
    }

    /// <summary>Makes the next <see cref="GetActiveAsync"/> of <paramref name="purpose"/> read the database.</summary>
    public void Invalidate(ClientKeyPurpose purpose) => _entries.TryRemove(purpose, out _);

    private bool TryGetFresh(ClientKeyPurpose purpose, out StoredClientKeyDto? key)
    {
        var maxAge = TimeSpan.FromSeconds(Math.Max(1, _options.CurrentValue.ClientKeyReloadSeconds));
        if (_entries.TryGetValue(purpose, out var entry) && _clock.GetUtcNow() - entry.LoadedAt < maxAge)
        {
            key = entry.Key;
            return true;
        }

        key = null;
        return false;
    }
}
