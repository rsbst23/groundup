using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Services.ClientKeys;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GroundUp.Auth.Api.HealthChecks;

/// <summary>
/// The API's sign-in keys as a health check (GU-143 Requirement 10.1): unhealthy with no Active key, degraded when a
/// rotation is stuck, clients are behind, or a key that needs a person is near its date. A thin adapter: the state is
/// worked out by <see cref="IClientKeyHealthService"/> from the keys table, never from the identity provider (G11).
/// </summary>
public sealed class ClientKeysHealthCheck : IHealthCheck
{
    /// <summary>The check's name in the health report.</summary>
    public const string Name = "client-keys";

    private readonly IClientKeyHealthService _health;

    /// <summary>
    /// Initializes a new instance of <see cref="ClientKeysHealthCheck"/>.
    /// </summary>
    public ClientKeysHealthCheck(IClientKeyHealthService health) => _health = health;

    /// <inheritdoc />
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var state = await _health.EvaluateAsync(cancellationToken);
        return state.Status switch
        {
            ClientKeyHealthStatus.Healthy => HealthCheckResult.Healthy(state.Description, state.Data),
            ClientKeyHealthStatus.Degraded => HealthCheckResult.Degraded(state.Description, data: state.Data),
            _ => new HealthCheckResult(context.Registration.FailureStatus, state.Description, data: state.Data)
        };
    }
}
