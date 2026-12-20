namespace GroundUp.Auth.Core.Enums;

/// <summary>How the API's sign-in keys stand (GU-143), in the health check's three states.</summary>
public enum ClientKeyHealthStatus
{
    /// <summary>Every client carries the keys and nothing needs a person.</summary>
    Healthy,

    /// <summary>Signing works, but something needs attention: a rotation stuck, clients behind, a key near its date.</summary>
    Degraded,

    /// <summary>No sign-in to the identity provider can work: there is no Active key.</summary>
    Unhealthy
}
