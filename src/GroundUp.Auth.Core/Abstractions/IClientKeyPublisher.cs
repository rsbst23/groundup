using GroundUp.Auth.Core.Dtos;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Core.Abstractions;

/// <summary>
/// Writes the API's public client keys into the identity provider's clients and reads back what they carry (GU-143
/// design §6.2). Only the rotation decides which keys are published; the publisher writes and reads. Implemented by
/// the identity provider package (<c>GroundUp.Auth.Keycloak</c>); without one registered, nothing is rotated.
/// </summary>
public interface IClientKeyPublisher
{
    /// <summary>Whether the publisher can reach the identity provider's admin API (set up by the setup wizard).</summary>
    bool IsConfigured { get; }

    /// <summary>
    /// Every client that must carry the published keys of the Keycloak clients purpose: the shared realm's clients and
    /// the app client of each realm in <paramref name="enterpriseRealms"/>.
    /// </summary>
    Task<IReadOnlyList<ClientKeyTarget>> ListTargetsAsync(IReadOnlyList<string> enterpriseRealms, CancellationToken cancellationToken = default);

    /// <summary>Makes <paramref name="target"/> carry exactly <paramref name="keys"/> (each with its <c>kid</c>).</summary>
    Task<OperationResult> PublishAsync(ClientKeyTarget target, IReadOnlyList<JsonWebKeyDto> keys, CancellationToken cancellationToken = default);

    /// <summary>The keys <paramref name="target"/> carries now, or that its realm or client does not exist.</summary>
    Task<OperationResult<ClientKeyTargetState>> ReadAsync(ClientKeyTarget target, CancellationToken cancellationToken = default);
}
