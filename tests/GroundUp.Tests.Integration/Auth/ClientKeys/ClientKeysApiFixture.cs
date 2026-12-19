using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Tests.Common.Fixtures;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Tests.Integration.Auth.ClientKeys;

/// <summary>
/// The auth test host with an in-memory identity provider for the API's client keys (GU-143): the administration
/// endpoints and the health check run against the real rotator, keys table and database key provider, and
/// <see cref="Publisher"/> plays the clients the keys are published to.
/// </summary>
public sealed class ClientKeysApiFixture : AuthFlowTestFixture
{
    /// <summary>The clients the keys are published to.</summary>
    public FakeClientKeyPublisher Publisher { get; } = new();

    /// <inheritdoc />
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        base.ConfigureTestServices(services);
        services.RemoveAll<IClientKeyPublisher>();
        services.AddSingleton<IClientKeyPublisher>(Publisher);
    }
}

/// <summary>xUnit collection sharing one <see cref="ClientKeysApiFixture"/>; its tests run one at a time.</summary>
[CollectionDefinition("ClientKeysApi")]
public sealed class ClientKeysApiCollection : ICollectionFixture<ClientKeysApiFixture>
{
}
