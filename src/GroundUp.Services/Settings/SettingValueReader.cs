using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;

namespace GroundUp.Services.Settings;

/// <summary>
/// A stored value as a reader sees it (GU-91): decrypted, its secret reference resolved, and masked
/// when the setting is secret. Null when it cannot be read (no provider, an unresolved reference).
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
            return SecretMask;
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
}