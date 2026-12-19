using GroundUp.Data.Abstractions;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Data.Postgres.Seeders;

/// <summary>
/// Removes the Keycloak client-secret settings of deployments set up before GU-143 (G16): the clients now
/// authenticate with the API's keys, so <c>auth.keycloak.admin-client-secret</c> and
/// <c>auth.keycloak.provisioning-client-secret</c> are deleted with their stored values (encrypted secrets that would
/// otherwise stay in the database). Does nothing once they are gone.
/// </summary>
public sealed class RetiredClientSecretSettingsSeeder : IDataSeeder
{
    /// <summary>The settings this removes.</summary>
    public static readonly IReadOnlyList<string> RetiredKeys =
    [
        "auth.keycloak.admin-client-secret",
        "auth.keycloak.provisioning-client-secret"
    ];

    private readonly ISettingsAdminRepository _settings;
    private readonly ILogger<RetiredClientSecretSettingsSeeder> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="RetiredClientSecretSettingsSeeder"/>.
    /// </summary>
    public RetiredClientSecretSettingsSeeder(ISettingsAdminRepository settings, ILogger<RetiredClientSecretSettingsSeeder> logger)
    {
        _settings = settings;
        _logger = logger;
    }

    /// <inheritdoc />
    /// <remarks>After the auth settings (30).</remarks>
    public int Order => 31;

    /// <inheritdoc />
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var definitions = await _settings.GetAllDefinitionsAsync(cancellationToken);
        foreach (var retired in definitions.Where(d => RetiredKeys.Contains(d.Key, StringComparer.Ordinal)))
        {
            // The values go with the definition (cascade)
            var deleted = await _settings.DeleteDefinitionAsync(retired.Id, cancellationToken);
            if (deleted.Success)
            {
                _logger.LogInformation("Removed the retired setting {Setting} and its values: Keycloak clients sign in with the API's keys", retired.Key);
            }
            else
            {
                _logger.LogWarning("The retired setting {Setting} could not be removed: {Reason}", retired.Key, deleted.Message);
            }
        }
    }
}
