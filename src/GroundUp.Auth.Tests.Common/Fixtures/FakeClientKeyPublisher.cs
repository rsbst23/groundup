using System.Collections.Concurrent;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Tests.Common.Fixtures;

/// <summary>
/// An in-memory identity provider for the API's client keys (GU-143): each target client holds the <c>kid</c>s it was
/// last given. Tests can make a target fail, remove its client or its realm, and change its keys by hand. Thread-safe,
/// so several rotators can share it.
/// </summary>
public sealed class FakeClientKeyPublisher : IClientKeyPublisher
{
    /// <summary>The shared realm's clients, always targets.</summary>
    public static readonly IReadOnlyList<ClientKeyTarget> SharedTargets =
    [
        new("shared", "admin-client", IsEnterpriseRealm: false),
        new("shared", "app-client", IsEnterpriseRealm: false)
    ];

    private readonly ConcurrentDictionary<ClientKeyTarget, IReadOnlySet<string>> _kids = new();
    private readonly ConcurrentDictionary<ClientKeyTarget, bool> _failing = new();
    private readonly ConcurrentDictionary<string, bool> _missingRealms = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<ClientKeyTarget, bool> _missingClients = new();

    /// <inheritdoc />
    public bool IsConfigured { get; set; } = true;

    /// <summary>How many writes were made, per target.</summary>
    public ConcurrentDictionary<ClientKeyTarget, int> Writes { get; } = new();

    /// <summary>The app client of an enterprise realm.</summary>
    public static ClientKeyTarget EnterpriseTarget(string realm) => new(realm, "app-client", IsEnterpriseRealm: true);

    /// <summary>The <c>kid</c>s <paramref name="target"/> carries (empty if never written).</summary>
    public IReadOnlySet<string> KidsOf(ClientKeyTarget target) => _kids.TryGetValue(target, out var kids) ? kids : new HashSet<string>();

    /// <summary>Makes writes and reads of <paramref name="target"/> fail (or work again).</summary>
    public void SetFailing(ClientKeyTarget target, bool failing) => _failing[target] = failing;

    /// <summary>Makes <paramref name="realm"/> missing (or present again).</summary>
    public void SetRealmMissing(string realm, bool missing) => _missingRealms[realm] = missing;

    /// <summary>Makes <paramref name="target"/>'s client missing (or present again).</summary>
    public void SetClientMissing(ClientKeyTarget target, bool missing) => _missingClients[target] = missing;

    /// <summary>Changes <paramref name="target"/>'s keys as a person would in the identity provider's console.</summary>
    public void SetKidsByHand(ClientKeyTarget target, params string[] kids) => _kids[target] = kids.ToHashSet(StringComparer.Ordinal);

    /// <inheritdoc />
    public Task<IReadOnlyList<ClientKeyTarget>> ListTargetsAsync(IReadOnlyList<string> enterpriseRealms, CancellationToken cancellationToken = default)
        => Task.FromResult<IReadOnlyList<ClientKeyTarget>>([.. SharedTargets, .. enterpriseRealms.Select(EnterpriseTarget)]);

    /// <inheritdoc />
    public Task<OperationResult> PublishAsync(ClientKeyTarget target, IReadOnlyList<JsonWebKeyDto> keys, CancellationToken cancellationToken = default)
    {
        if (IsFailing(target) || IsGone(target))
        {
            return Task.FromResult(OperationResult.Fail("The identity provider is not reachable.", 502));
        }

        _kids[target] = keys.Select(k => k.Kid!).ToHashSet(StringComparer.Ordinal);
        Writes.AddOrUpdate(target, 1, (_, count) => count + 1);
        return Task.FromResult(OperationResult.Ok());
    }

    /// <inheritdoc />
    public Task<OperationResult<ClientKeyTargetState>> ReadAsync(ClientKeyTarget target, CancellationToken cancellationToken = default)
    {
        if (IsFailing(target))
        {
            return Task.FromResult(OperationResult<ClientKeyTargetState>.Fail("The identity provider is not reachable.", 502));
        }

        var state = _missingRealms.TryGetValue(target.Realm, out var realmMissing) && realmMissing ? ClientKeyTargetState.RealmMissing
            : _missingClients.TryGetValue(target, out var clientMissing) && clientMissing ? ClientKeyTargetState.ClientMissing
            : ClientKeyTargetState.Present(KidsOf(target));
        return Task.FromResult(OperationResult<ClientKeyTargetState>.Ok(state));
    }

    private bool IsFailing(ClientKeyTarget target) => _failing.TryGetValue(target, out var failing) && failing;

    private bool IsGone(ClientKeyTarget target)
        => (_missingRealms.TryGetValue(target.Realm, out var realm) && realm) || (_missingClients.TryGetValue(target, out var client) && client);
}
