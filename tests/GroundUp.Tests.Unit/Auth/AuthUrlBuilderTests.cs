using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Auth.Tests.Common.Fixtures;
using GroundUp.Core.Results;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth;

/// <summary>
/// <see cref="AuthUrlBuilderService"/>: the authorization request it pushes to the identity provider (PAR, GU-143) and
/// the short URL it returns. What used to be in the URL is read from the pushed parameters.
/// </summary>
public sealed class AuthUrlBuilderTests
{
    private const string Callback = "https://app.example.com/auth/callback";

    private readonly KeycloakOptions _keycloakOptions;
    private readonly IIdentityProviderService _identityProvider = Substitute.For<IIdentityProviderService>();
    private readonly PushedAuthorizationRequests _pushed;
    private readonly AuthUrlBuilderService _sut;

    public AuthUrlBuilderTests()
    {
        _keycloakOptions = new KeycloakOptions
        {
            PublicBaseUrl = "https://keycloak.example.com",
            SharedRealmName = "shared-realm",
            AppClientId = "groundup-app"
        };

        _pushed = PushedAuthorizationRequests.Configure(_identityProvider);
        _sut = new AuthUrlBuilderService(Options.Create(_keycloakOptions), _identityProvider);
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_EnterpriseTenantWithRealmName_PushesToAndUsesEnterpriseTenantRealm()
    {
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest("bigco-realm", "https://bigco.example.com/auth/callback"));

        result.Success.Should().BeTrue();
        result.Data!.AuthorizationUrl.Should().Contain("/realms/bigco-realm/protocol/openid-connect/auth");
        _pushed.PushedFor(result.Data.AuthorizationUrl).Realm.Should().Be("bigco-realm");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_NullRealmOverride_PushesToAndUsesSharedRealmName()
    {
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback));

        result.Success.Should().BeTrue();
        result.Data!.AuthorizationUrl.Should().Contain("/realms/shared-realm/protocol/openid-connect/auth");
        _pushed.PushedFor(result.Data.AuthorizationUrl).Realm.Should().Be("shared-realm");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_ValidConfig_UrlCarriesOnlyTheClientIdAndTheRequestUri()
    {
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback, LoginHint: "ana@example.com"));

        var url = new Uri(result.Data!.AuthorizationUrl);
        url.GetLeftPart(UriPartial.Path).Should().Be("https://keycloak.example.com/realms/shared-realm/protocol/openid-connect/auth");
        var query = System.Web.HttpUtility.ParseQueryString(url.Query);
        query.AllKeys.Should().BeEquivalentTo(["client_id", "request_uri"]);
        query["client_id"].Should().Be("groundup-app");
        query["request_uri"].Should().StartWith(PushedAuthorizationRequests.RequestUriPrefix);
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_IdentityProviderHint_IsPushedAndInTheUrl()
    {
        // GU-69 part 2: Keycloak 26.3 reads kc_idp_hint from the URL only, so it is in both (design R3)
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest("bigco-realm", Callback, IdentityProviderHint: "corp entra"));

        var query = System.Web.HttpUtility.ParseQueryString(new Uri(result.Data!.AuthorizationUrl).Query);
        query["kc_idp_hint"].Should().Be("corp entra");
        _pushed.For(result.Data.AuthorizationUrl)["kc_idp_hint"].Should().Be("corp entra");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_NoIdentityProviderHint_SendsNone()
    {
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest("bigco-realm", Callback));

        result.Data!.AuthorizationUrl.Should().NotContain("kc_idp_hint");
        _pushed.For(result.Data.AuthorizationUrl).Should().NotContainKey("kc_idp_hint");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_PushRefused_ReturnsTheFailure_AndNoUrl()
    {
        _identityProvider
            .PushAuthorizationRequestAsync(Arg.Any<string>(), Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<PushedAuthorizationRequestDto>.Fail("The identity provider could not start the sign-in.", 502, AuthErrorCodes.IdpError));

        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback));

        result.Success.Should().BeFalse();
        result.StatusCode.Should().Be(502);
        result.ErrorCode.Should().Be(AuthErrorCodes.IdpError);
        result.Data.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task BuildAuthorizationUrlAsync_PublicBaseUrlNullOrWhitespace_ReturnsFailure_AndPushesNothing(string? publicBaseUrl)
    {
        _keycloakOptions.PublicBaseUrl = publicBaseUrl!;

        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback));

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be("MISSING_CONFIGURATION");
        result.Message.Should().Contain("PublicBaseUrl");
        await NothingPushedAsync();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task BuildAuthorizationUrlAsync_AppClientIdNullOrWhitespace_ReturnsFailure_AndPushesNothing(string? appClientId)
    {
        _keycloakOptions.AppClientId = appClientId!;

        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback));

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be("MISSING_CONFIGURATION");
        result.Message.Should().Contain("AppClientId");
        await NothingPushedAsync();
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_ValidConfig_PushesResponseTypeCode()
    {
        (await PushedAsync(new AuthUrlRequest(null, Callback)))["response_type"].Should().Be("code");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_ValidConfig_PushesScopeOpenidEmailProfile()
    {
        (await PushedAsync(new AuthUrlRequest(null, Callback)))["scope"].Should().Be("openid email profile");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_ValidConfig_PushesClientId()
    {
        _keycloakOptions.AppClientId = "my-client-id";

        (await PushedAsync(new AuthUrlRequest(null, Callback)))["client_id"].Should().Be("my-client-id");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_ValidConfig_PushesTheStateAndNonceItReturns()
    {
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback));

        var pushed = _pushed.For(result.Data!.AuthorizationUrl);
        result.Data.StateToken.Should().NotBeNullOrWhiteSpace();
        result.Data.Nonce.Should().NotBeNullOrWhiteSpace();
        pushed["state"].Should().Be(result.Data.StateToken);
        pushed["nonce"].Should().Be(result.Data.Nonce);
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_ValidConfig_PushesTheChallengeOfTheVerifierItReturns()
    {
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback));

        var pushed = _pushed.For(result.Data!.AuthorizationUrl);
        pushed["code_challenge_method"].Should().Be("S256");
        var expected = Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.ASCII.GetBytes(result.Data.CodeVerifier)))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        pushed["code_challenge"].Should().Be(expected);
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_ValidConfig_PushesTheRedirectUri()
    {
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback));

        _pushed.For(result.Data!.AuthorizationUrl)["redirect_uri"].Should().Be(Callback);
        result.Data.RedirectUri.Should().Be(Callback);
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_ValidConfig_ResultContainsAllGeneratedValues()
    {
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback));

        result.Success.Should().BeTrue();
        var data = result.Data!;
        data.AuthorizationUrl.Should().NotBeNullOrWhiteSpace();
        data.StateToken.Should().NotBeNullOrWhiteSpace();
        data.Nonce.Should().NotBeNullOrWhiteSpace();
        data.CodeVerifier.Should().NotBeNullOrWhiteSpace();
        data.RedirectUri.Should().Be(Callback);

        // State and Nonce should be distinct values
        data.StateToken.Should().NotBe(data.Nonce);

        // CodeVerifier should be between 43 and 128 characters per RFC 7636
        data.CodeVerifier.Length.Should().BeInRange(43, 128);
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_IsSignupTrue_PushesPromptCreate()
    {
        // prompt=create (Keycloak 26.1+) opens the registration form directly
        (await PushedAsync(new AuthUrlRequest(null, Callback, IsSignup: true)))["prompt"].Should().Be("create");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_IsSignupTrue_UrlAlsoCarriesPromptCreate()
    {
        // Keycloak 26.3 ignores a pushed prompt=create; only this one value is repeated in the URL
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback, IsSignup: true, LoginHint: "ana@example.com"));

        var query = System.Web.HttpUtility.ParseQueryString(new Uri(result.Data!.AuthorizationUrl).Query);
        query.AllKeys.Should().BeEquivalentTo(["client_id", "request_uri", "prompt"]);
        query["prompt"].Should().Be("create");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_IsSignupTrue_DoesNotUseKcActionRegister()
    {
        // kc_action=register was the wrong mechanism: kc_action runs a required action for an existing account, and
        // "register" is not one, so Keycloak ignored it
        (await PushedAsync(new AuthUrlRequest(null, Callback, IsSignup: true))).Should().NotContainKey("kc_action");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_IsSignupFalse_PushesNoPrompt()
    {
        // Login keeps Keycloak's standard login form
        (await PushedAsync(new AuthUrlRequest(null, Callback, IsSignup: false))).Should().NotContainKey("prompt");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_MaxAgeSet_PushesMaxAge()
    {
        (await PushedAsync(new AuthUrlRequest(null, Callback, MaxAgeSeconds: 28800)))["max_age"].Should().Be("28800");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_MaxAgeNotSet_PushesNoMaxAge()
    {
        (await PushedAsync(new AuthUrlRequest(null, Callback))).Should().NotContainKey("max_age");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_ForceLogin_PushesPromptLogin()
    {
        var pushed = await PushedAsync(new AuthUrlRequest(null, Callback, ForceLogin: true, MaxAgeSeconds: 600));

        pushed["prompt"].Should().Be("login");
        pushed["max_age"].Should().Be("600");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_SignupWithForceLogin_KeepsPromptCreate()
    {
        // A sign-up form always asks for credentials; prompt=create wins over prompt=login.
        (await PushedAsync(new AuthUrlRequest(null, Callback, IsSignup: true, ForceLogin: true)))["prompt"].Should().Be("create");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_IsSignupDefault_PushesNoPrompt()
    {
        (await PushedAsync(new AuthUrlRequest(null, Callback))).Should().NotContainKey("prompt");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_LoginHint_IsPushed_AndNotInTheUrl()
    {
        var result = await _sut.BuildAuthorizationUrlAsync(new AuthUrlRequest(null, Callback, LoginHint: "ana+test@example.com"));

        _pushed.For(result.Data!.AuthorizationUrl)["login_hint"].Should().Be("ana+test@example.com");
        result.Data.AuthorizationUrl.Should().NotContain("login_hint");
    }

    [Fact]
    public async Task BuildAuthorizationUrlAsync_NoLoginHint_LeavesItOut()
    {
        (await PushedAsync(new AuthUrlRequest(null, Callback))).Should().NotContainKey("login_hint");
    }

    private async Task<IReadOnlyDictionary<string, string>> PushedAsync(AuthUrlRequest request)
    {
        var result = await _sut.BuildAuthorizationUrlAsync(request);
        result.Success.Should().BeTrue(result.Message);
        return _pushed.For(result.Data!.AuthorizationUrl);
    }

    private Task NothingPushedAsync() => _identityProvider.DidNotReceiveWithAnyArgs()
        .PushAuthorizationRequestAsync(default!, default!, default);
}
