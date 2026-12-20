using GroundUp.Auth.Core.Dtos;

namespace GroundUp.Auth.Services.ClientKeys;

/// <summary>
/// Works out how the API's sign-in keys stand for the health check (GU-143 Requirement 10.1, design §8, G2, G11), from
/// the keys table only: the result of the last check of the clients is stored on the Active key, so every instance
/// reports the same and polling never calls the identity provider.
/// </summary>
public interface IClientKeyHealthService
{
    /// <summary>The keys' state now.</summary>
    Task<ClientKeyHealthDto> EvaluateAsync(CancellationToken cancellationToken = default);
}