using GroundUp.Core.Configuration;
using Microsoft.Extensions.Options;

namespace GroundUp.Services.Configuration;

/// <summary>
/// Validates SetupOptions at startup. Clamps MaxRequestBodyBytes to a 4096-byte floor and requires the
/// application's Keycloak admin client id.
/// </summary>
public sealed class SetupOptionsValidator : IValidateOptions<SetupOptions>
{
    public ValidateOptionsResult Validate(string? name, SetupOptions options)
    {
        if (options.MaxRequestBodyBytes < 4096)
            options.MaxRequestBodyBytes = 4096;

        // The application names its Keycloak admin client; GroundUp does not choose one (GU-115)
        if (string.IsNullOrWhiteSpace(options.Keycloak.AdminClientId))
        {
            return ValidateOptionsResult.Fail(
                $"{SetupOptions.SectionName}:Keycloak:AdminClientId is required: the clientId of the service-account " +
                "client the setup wizard creates in Keycloak for the application's admin calls (for example my-app-admin).");
        }

        return ValidateOptionsResult.Success;
    }
}
