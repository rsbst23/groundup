namespace GroundUp.Auth.Core;

/// <summary>
/// The JWS algorithms a client key may use (GU-143): both FIPS 186-5 approved and allowed by FAPI 2.0. A new
/// algorithm (ML-DSA, GU-145) is added here and in a key provider; nothing else changes.
/// </summary>
public static class ClientKeyAlgorithms
{
    /// <summary>ECDSA on P-256 with SHA-256: the default.</summary>
    public const string ES256 = "ES256";

    /// <summary>RSASSA-PSS with SHA-256, a 3072-bit key when generated.</summary>
    public const string PS256 = "PS256";

    /// <summary>Every supported algorithm.</summary>
    public static IReadOnlyList<string> All { get; } = [ES256, PS256];

    /// <summary>Whether <paramref name="algorithm"/> is supported (exact, case-sensitive, as in a JWS header).</summary>
    public static bool IsSupported(string? algorithm) => algorithm is ES256 or PS256;
}
