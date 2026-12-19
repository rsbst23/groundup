using System.Collections.Concurrent;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Services;
using GroundUp.Core.Results;
using NSubstitute;

namespace GroundUp.Auth.Tests.Common.Fixtures;

/// <summary>
/// The identity provider's PAR endpoint for tests that substitute <see cref="IIdentityProviderService"/> (GU-143):
/// every push succeeds with a new <c>request_uri</c>, and the parameters pushed are kept under it. The authorization
/// URL then carries only <c>client_id</c> and <c>request_uri</c>, so a test reads what it used to find in the URL
/// (<c>state</c>, <c>prompt</c>, <c>login_hint</c>, <c>max_age</c>) with <see cref="For"/>.
/// </summary>
public sealed class PushedAuthorizationRequests
{
    /// <summary>The prefix RFC 9126 gives a <c>request_uri</c>.</summary>
    public const string RequestUriPrefix = "urn:ietf:params:oauth:request_uri:";

    private readonly ConcurrentDictionary<string, Pushed> _pushed = new(StringComparer.Ordinal);

    private PushedAuthorizationRequests()
    {
    }

    /// <summary>A pushed request: the realm it went to and its parameters.</summary>
    /// <param name="Realm">The realm.</param>
    /// <param name="Parameters">The parameters.</param>
    public sealed record Pushed(string Realm, IReadOnlyDictionary<string, string> Parameters);

    /// <summary>Makes <paramref name="identityProvider"/>'s PAR endpoint accept every push, recording it.</summary>
    public static PushedAuthorizationRequests Configure(IIdentityProviderService identityProvider)
    {
        var recorder = new PushedAuthorizationRequests();
        recorder.Attach(identityProvider);
        return recorder;
    }

    /// <summary>
    /// Sets the PAR answer on <paramref name="identityProvider"/> again (after a test cleared or changed the
    /// substitute), keeping what was recorded.
    /// </summary>
    public void Attach(IIdentityProviderService identityProvider)
    {
        identityProvider
            .PushAuthorizationRequestAsync(Arg.Any<string>(), Arg.Any<IReadOnlyDictionary<string, string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                var requestUri = RequestUriPrefix + Guid.NewGuid().ToString("N");
                _pushed[requestUri] = new Pushed(call.ArgAt<string>(0), new Dictionary<string, string>(call.ArgAt<IReadOnlyDictionary<string, string>>(1)));
                return OperationResult<PushedAuthorizationRequestDto>.Ok(new PushedAuthorizationRequestDto(requestUri, 60));
            });
    }

    /// <summary>
    /// The parameters pushed for <paramref name="authorizationUrl"/> (the URL an initiation returned, with its
    /// <c>request_uri</c>). Throws when the URL has none, or none was pushed under it.
    /// </summary>
    public IReadOnlyDictionary<string, string> For(string authorizationUrl) => PushedFor(authorizationUrl).Parameters;

    /// <summary>The push behind <paramref name="authorizationUrl"/>, with its realm.</summary>
    public Pushed PushedFor(string authorizationUrl)
    {
        var query = new Uri(authorizationUrl).Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(pair => pair.Split('=', 2))
            .ToDictionary(pair => Uri.UnescapeDataString(pair[0]), pair => pair.Length > 1 ? Uri.UnescapeDataString(pair[1]) : string.Empty);
        if (!query.TryGetValue("request_uri", out var requestUri))
        {
            throw new InvalidOperationException($"The authorization URL has no request_uri: {authorizationUrl}");
        }

        return _pushed.TryGetValue(requestUri, out var pushed)
            ? pushed
            : throw new InvalidOperationException($"Nothing was pushed under {requestUri}.");
    }
}
