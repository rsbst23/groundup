namespace GroundUp.Auth.Core.Dtos;

/// <summary>A request to rotate the Keycloak clients' key now (GU-143 design §6.6).</summary>
/// <param name="Immediately">
/// Removes the old key from every client at once, without the grace period: for a compromised key. A sign-in in flight
/// on another instance may fail once.
/// </param>
public sealed record RotateClientKeysDto(bool Immediately = false);
