using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Services.ClientKeys;

namespace GroundUp.Tests.Unit.Auth.ClientKeys;

/// <summary>
/// GU-143: the repair answers with the API's error codes, not the setup wizard's lower-case ones it reuses.
/// </summary>
public sealed class ClientKeyRepairErrorCodeTests
{
    [Theory]
    [InlineData("keycloak_credentials_rejected", "KEYCLOAK_CREDENTIALS_REJECTED")]
    [InlineData("precondition_step_missing", "PRECONDITION_STEP_MISSING")]
    [InlineData("client_keys_missing", "CLIENT_KEYS_MISSING")]
    [InlineData("keycloak_error", AuthErrorCodes.IdpError)]
    [InlineData(null, null)]
    public void ApiErrorCode_SetupCode_IsTheApisCode(string? setupCode, string? expected)
        => ClientKeyAdministrationService.ApiErrorCode(setupCode).Should().Be(expected);
}