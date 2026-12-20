using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;

namespace GroundUp.Services.Settings;

/// <summary>
/// A stored value as a reader sees it (GU-91): decrypted, its secret reference resolved, and masked
/// when the setting is secret. Null when it cannot be read (no provider, an unresolved reference).
/// An empty secret is not masked: it is not set, and the mask would say it is.
/// </summary>
internal static class SettingValueReader
{
    public const string SecretMask = "***REDACTED***";

    public static async Task<string?> ReadAsync(
        SettingDefinitionDto definition,
        string? stored,
        ISettingEncryptionProvider? encryptionProvider,
        ISecretResolver? secretResolver,
        CancellationToken cancellationToken)
    {
        if (stored is null)
        {
            return null;
        }

        if (definition.IsSecret)
        {
            return Mask(stored);
        }

        var value = stored;
        if (definition.IsEncrypted && !string.IsNullOrWhiteSpace(value))
        {
            if (encryptionProvider is null)
            {
                return null;
            }

            value = encryptionProvider.Decrypt(value);
        }

        if (value.StartsWith("secretref://", StringComparison.Ordinal) && secretResolver is not null)
        {
            value = await secretResolver.ResolveAsync(value, cancellationToken);
        }

        return value;
    }

    /// <summary>A secret's value as readers see it: the mask when it holds something, as it is when empty or null.</summary>
    public static string? Mask(string? value) => string.IsNullOrEmpty(value) ? value : SecretMask;
}