namespace GroundUp.Services.Setup.Keycloak;

/// <summary>What <see cref="KeycloakClientsConfigurator"/> configured.</summary>
/// <param name="AdminClientId">The shared realm's admin client.</param>
/// <param name="ProvisioningClientId">The master realm's provisioning client, when the application names one.</param>
public sealed record KeycloakClientsResult(string AdminClientId, string? ProvisioningClientId);
