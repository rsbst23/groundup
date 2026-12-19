using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Tests.Common.Fixtures;
using GroundUp.Core.Results;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-143 task 7 through the HTTP pipeline: a sign-in pushes its request to the identity provider (PAR) and returns a
/// URL with only the client id and the reference; the flow state matches what was pushed; when the push fails the
/// sign-in stops with <c>IDP_ERROR</c> before anything is stored or redirected (Requirement 7.3, G13).
/// </summary>
[Collection("AuthFlow")]
public sealed class PushedAuthorizationFlowTests : AuthFlowTestBase
{
    public PushedAuthorizationFlowTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Login_PushesTheRequest_AndTheUrlCarriesOnlyTheReference()
    {
        var response = await Client.PostAsync("/auth/login", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var redirectUrl = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("redirectUrl").GetString()!;
        var url = new Uri(redirectUrl);
        url.GetLeftPart(UriPartial.Path).Should().Be(
            $"{AuthFlowTestFixture.TestKeycloakPublicBaseUrl}/realms/{AuthFlowTestFixture.TestKeycloakRealm}/protocol/openid-connect/auth");
        System.Web.HttpUtility.ParseQueryString(url.Query).AllKeys.Should().BeEquivalentTo(["client_id", "request_uri"]);

        var pushed = Fixture.PushedRequests.PushedFor(redirectUrl);
        pushed.Realm.Should().Be(AuthFlowTestFixture.TestKeycloakRealm);
        var state = await GetFlowStateByStateTokenAsync(pushed.Parameters["state"]);
        state.Should().NotBeNull("the flow state is the one whose state was pushed");
        pushed.Parameters["nonce"].Should().Be(state!.Nonce);
        pushed.Parameters["redirect_uri"].Should().Be(state.RedirectUri);
    }

    [Fact]
    public async Task Login_PushRefused_Returns502IdpError_AndStoresAndSetsNothing()
    {
        await using (var before = Fixture.CreateAuthDbContext())
        {
            var countBefore = await before.AuthFlowStates.CountAsync();
            Fixture.MockIdentityProviderService
                .PushAuthorizationRequestAsync(Arg.Any<string>(), Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>())
                .Returns(OperationResult<PushedAuthorizationRequestDto>.Fail("The identity provider could not start the sign-in.", 502, AuthErrorCodes.IdpError));

            try
            {
                var response = await Client.PostAsync("/auth/login?returnUrl=%2Fsession", null);

                response.StatusCode.Should().Be(HttpStatusCode.BadGateway);
                (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString().Should().Be(AuthErrorCodes.IdpError);
                response.Headers.TryGetValues("Set-Cookie", out _).Should().BeFalse("no state cookie is set");
                await using var after = Fixture.CreateAuthDbContext();
                (await after.AuthFlowStates.CountAsync()).Should().Be(countBefore, "the flow state is written only after the push");
            }
            finally
            {
                // The other tests of the collection share the fixture's identity provider
                Fixture.PushedRequests.Attach(Fixture.MockIdentityProviderService);
            }
        }
    }
}
