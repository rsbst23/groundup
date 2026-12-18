using GroundUp.Auth.Core.Dtos;

namespace GroundUp.Auth.Core.Abstractions;

/// <summary>
/// A key a provider created or imported (GU-143): its handle, stored in the keys table, and its public key (without
/// a <c>kid</c>; the caller gives it one).
/// </summary>
/// <param name="ProviderReference">The provider's handle to the private key.</param>
/// <param name="PublicJwk">The public key.</param>
public sealed record ProviderKey(string ProviderReference, JsonWebKeyDto PublicJwk);
