using GroundUp.Auth.Tests.Common.Fixtures;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Tests.Host.Data;
using GroundUp.Tests.Integration.Setup;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Tests.Integration.Auth.Keycloak;

/// <summary>
/// The test host in setup mode for running the setup wizard's <c>keycloak-bootstrap</c> step against the Keycloak
/// container (GU-143): the wizard, the auth module's client keys and their database provider as the host registers
/// them, on one Postgres with both contexts. Tests point the wizard at the container through its own
/// <c>identity-provider</c> step, so this factory needs no Keycloak address.
/// </summary>
public sealed class KeycloakSetupApiFactory : GroundUpAuthWebApplicationFactory<GroundUp.Tests.Host.Program, HostDbContext>
{
    /// <summary>The bootstrap admin token the setup endpoints accept.</summary>
    public const string BootstrapToken = "keycloak-setup-bootstrap-admin-token-at-least-32-chars";

    private static readonly byte[] MasterKey = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    /// <summary>The provisioning client this host names in the master realm, one per factory.</summary>
    public string ProvisioningClientId { get; } = $"provisioning-{Guid.NewGuid():N}"[..28];

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.UseSetting("GroundUp:BootstrapAdminToken", BootstrapToken);
        builder.UseSetting("GroundUp:MasterKey", Convert.ToBase64String(MasterKey));
        builder.UseSetting("GroundUp:Setup:Keycloak:ProvisioningClientId", ProvisioningClientId);
    }

    /// <summary>The System and Tenant levels with the test ids, so tests can seed a System Admin (<see cref="Scopes.TestLevels"/>).</summary>
    protected override async Task SeedBeforeHostStartAsync()
    {
        await using var context = new HostDbContext(
            new Microsoft.EntityFrameworkCore.DbContextOptionsBuilder<HostDbContext>().UseNpgsql(ConnectionString).Options);
        await Scopes.TestLevels.EnsureAsync(context);
    }

    /// <inheritdoc />
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        // Setup mode throughout (the setup endpoints accept the bootstrap token; the System Admin endpoints a test token,
        // as after setup), and every setting read fresh (each test names its realm)
        services.RemoveAll<IBootstrapStateService>();
        services.AddScoped<IBootstrapStateService, SetupWizardTestBootstrapStateService>();
        services.RemoveAll<IMasterKeyProvider>();
        services.AddSingleton<IMasterKeyProvider>(new TestMasterKeyProvider(MasterKey));
        services.Configure<SettingsCacheOptions>(o => o.CacheDuration = TimeSpan.Zero);
        services.RemoveAll<IScopeChainProvider>();
        services.AddScoped<IScopeChainProvider, SetupWizardTestScopeChainProvider>();
    }
}
