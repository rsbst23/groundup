using GroundUp.Auth.Core.Enums;

namespace GroundUp.Auth.Core.Dtos;

/// <summary>
/// How the API's sign-in keys stand, for the health check (GU-143 Requirement 10.1). Read from the keys table only,
/// never from the identity provider, so it is cheap to poll (G11).
/// </summary>
/// <param name="Status">Healthy, Degraded or Unhealthy.</param>
/// <param name="Description">What is wrong and what to do, or that all is well.</param>
/// <param name="Data">Key ids, dates and counts for the health report; never key material.</param>
public sealed record ClientKeyHealthDto(ClientKeyHealthStatus Status, string Description, IReadOnlyDictionary<string, object> Data);
