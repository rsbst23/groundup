namespace GroundUp.Auth.Core.Abstractions;

/// <summary>
/// One identity provider client that carries the API's published keys (GU-143).
/// </summary>
/// <param name="Realm">The realm the client is in.</param>
/// <param name="ClientId">The client's id.</param>
/// <param name="IsEnterpriseRealm">Whether the realm is an enterprise organization's (GU-69); such a realm that no longer exists is skipped.</param>
public sealed record ClientKeyTarget(string Realm, string ClientId, bool IsEnterpriseRealm);
