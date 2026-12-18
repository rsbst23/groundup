namespace GroundUp.Services.Setup.Keycloak;

/// <summary>Token response from Keycloak's token endpoint.</summary>
public sealed record KeycloakTokenResponse(
    [property: System.Text.Json.Serialization.JsonPropertyName("access_token")]
    string AccessToken);

/// <summary>Keycloak client representation (subset of fields we need).</summary>
public sealed record KeycloakClientRepresentation(
    [property: System.Text.Json.Serialization.JsonPropertyName("id")]
    string Id,
    [property: System.Text.Json.Serialization.JsonPropertyName("clientId")]
    string ClientId,
    [property: System.Text.Json.Serialization.JsonPropertyName("secret")]
    string? Secret);

/// <summary>Keycloak role representation.</summary>
public sealed record KeycloakRoleRepresentation(
    [property: System.Text.Json.Serialization.JsonPropertyName("id")]
    string Id,
    [property: System.Text.Json.Serialization.JsonPropertyName("name")]
    string Name);

/// <summary>Keycloak user representation (for service account lookup).</summary>
public sealed record KeycloakUserRepresentation(
    [property: System.Text.Json.Serialization.JsonPropertyName("id")]
    string Id);

/// <summary>A user's role mappings: realm roles, and client roles by client (<c>GET .../users/{id}/role-mappings</c>).</summary>
public sealed record KeycloakRoleMappingsRepresentation(
    [property: System.Text.Json.Serialization.JsonPropertyName("realmMappings")]
    IReadOnlyList<KeycloakRoleRepresentation>? RealmMappings,
    [property: System.Text.Json.Serialization.JsonPropertyName("clientMappings")]
    IReadOnlyDictionary<string, KeycloakClientMappingsRepresentation>? ClientMappings);

/// <summary>A user's roles of one client.</summary>
public sealed record KeycloakClientMappingsRepresentation(
    [property: System.Text.Json.Serialization.JsonPropertyName("id")]
    string Id,
    [property: System.Text.Json.Serialization.JsonPropertyName("client")]
    string Client,
    [property: System.Text.Json.Serialization.JsonPropertyName("mappings")]
    IReadOnlyList<KeycloakRoleRepresentation> Mappings);

/// <summary>
/// The provisioning client after <see cref="KeycloakAdminHttpClient.EnsureProvisioningClientAsync"/>: its secret,
/// whether the call created it, and the role changes the call made (empty when it was already right).
/// </summary>
public sealed record ProvisioningClientResult(
    string Secret, bool Created, IReadOnlyList<string> RolesAdded, IReadOnlyList<string> RolesRemoved);

/// <summary>Client secret response.</summary>
public sealed record KeycloakClientSecretResponse(
    [property: System.Text.Json.Serialization.JsonPropertyName("value")]
    string Value);
