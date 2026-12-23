using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Data.Postgres;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Data.Postgres;
using GroundUp.Data.Postgres.Interceptors;
using GroundUp.Tests.Common.Diagnostics;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.Tokens;
using NSubstitute;
using Testcontainers.PostgreSql;
using Xunit;

namespace GroundUp.Auth.Tests.Common.Fixtures;

/// <summary>
/// An auth-enabled test host for an application built on GroundUp (GU-115): the application's
/// <typeparamref name="TEntryPoint"/> with its <typeparamref name="TContext"/> and GroundUp's
/// <see cref="AuthDbContext"/> on one Testcontainers Postgres, migrated before the host starts, the
/// data seeders' scope levels and built-in Admin roles, a controllable clock, the identity provider
/// replaced by mocks, and test tokens. Derived fixtures add their own services and seed data through
/// <see cref="ConfigureTestServices"/> and <see cref="SeedBeforeHostStartAsync"/>.
/// </summary>
/// <typeparam name="TEntryPoint">The application's entry point (its <c>Program</c>).</typeparam>
/// <typeparam name="TContext">The application's DbContext (with GroundUp's tables).</typeparam>
public abstract class GroundUpAuthWebApplicationFactory<TEntryPoint, TContext> : WebApplicationFactory<TEntryPoint>, IAsyncLifetime
    where TEntryPoint : class
    where TContext : GroundUpDbContext
{
    /// <summary>The JWT signing key the host validates and <see cref="GenerateTestToken"/> signs with.</summary>
    public const string TestSigningKey = "integration-test-signing-key-that-is-at-least-32-bytes-long!";

    /// <summary>The identity provider's public address in tests (never contacted).</summary>
    public const string TestKeycloakPublicBaseUrl = "http://keycloak.test";

    /// <summary>The shared realm's name in tests.</summary>
    public const string TestKeycloakRealm = "test-realm";

    /// <summary>The public client the app signs users in with, in tests.</summary>
    public const string TestKeycloakClientId = TestIdTokenValidator.Audience;

    /// <summary>The setup wizard's admin client in tests (the application names it, GU-115).</summary>
    public const string TestAdminClientId = "test-admin";

    private readonly PostgreSqlContainer _container = new PostgreSqlBuilder("postgres:16-alpine")
        .Build();

    /// <summary>The clock the application uses, for time-sensitive tests (token refresh, session length).</summary>
    public FakeTimeProvider TimeProvider { get; } = new();

    /// <summary>The identity provider: tests set its answers for code exchange and user info.</summary>
    public IIdentityProviderService MockIdentityProviderService { get; } = Substitute.For<IIdentityProviderService>();

    /// <summary>
    /// The identity provider's PAR endpoint (GU-143): every push succeeds and is recorded. Tests read what a sign-in
    /// asked for (<c>state</c>, <c>prompt</c>, <c>login_hint</c>, <c>max_age</c>) with
    /// <see cref="PushedAuthorizationRequests.For"/> on the URL it returned.
    /// </summary>
    public PushedAuthorizationRequests PushedRequests { get; }

    /// <summary>
    /// Initializes a new instance of <see cref="GroundUpAuthWebApplicationFactory{TEntryPoint, TContext}"/>.
    /// </summary>
    protected GroundUpAuthWebApplicationFactory()
    {
        PushedRequests = PushedAuthorizationRequests.Configure(MockIdentityProviderService);
    }

    /// <summary>
    /// The identity provider's admin client. By default no account is found by email, so an invitee
    /// gets the registration page; tests change the answer per call.
    /// </summary>
    public IIdentityProviderAdminService MockIdentityProviderAdminService { get; } = CreateAdminServiceMock();

    /// <summary>
    /// The identity provider's realm provisioner (GU-69): configured, and every call succeeds unless a test sets
    /// otherwise. Shared by the tests of one fixture; a test that changes it resets it with <see cref="ResetProvisioner"/>.
    /// </summary>
    public IIdentityProviderProvisioner MockProvisioner { get; } = CreateProvisionerMock();

    /// <summary>Puts <see cref="MockProvisioner"/> back to configured, every call succeeding, no calls recorded.</summary>
    public void ResetProvisioner()
    {
        MockProvisioner.ClearReceivedCalls();
        ConfigureProvisionerMock(MockProvisioner);
    }

    private static IIdentityProviderProvisioner CreateProvisionerMock()
    {
        var mock = Substitute.For<IIdentityProviderProvisioner>();
        ConfigureProvisionerMock(mock);
        return mock;
    }

    private static void ConfigureProvisionerMock(IIdentityProviderProvisioner mock)
    {
        mock.IsConfigured.Returns(true);
        mock.CreateRealmAsync(default!, default).ReturnsForAnyArgs(OperationResult.Ok());
        mock.CreateAppClientAsync(default!, default!, default).ReturnsForAnyArgs(OperationResult.Ok());
        mock.DeleteRealmAsync(default!, default).ReturnsForAnyArgs(OperationResult.Ok());
        mock.RealmExistsAsync(default!, default).ReturnsForAnyArgs(OperationResult<bool>.Ok(false));
        mock.UpdateRealmSettingsAsync(default!, default!, default).ReturnsForAnyArgs(OperationResult.Ok());
        mock.SetRegistrationAllowedAsync(default!, default, default).ReturnsForAnyArgs(OperationResult.Ok());
        mock.GetConsoleAccessAsync(default!, default, default).ReturnsForAnyArgs(
            OperationResult<GroundUp.Auth.Core.Dtos.RealmConsoleAccess>.Ok(new GroundUp.Auth.Core.Dtos.RealmConsoleAccess(new HashSet<string>(), new HashSet<string>(), [])));
        mock.SetIdentityProviderAdminAsync(default!, default!, default, default).ReturnsForAnyArgs(OperationResult.Ok());
        mock.RemoveConsoleRightAsync(default!, default!, default!, default).ReturnsForAnyArgs(OperationResult.Ok());
        mock.ConsoleUrl(default!).ReturnsForAnyArgs(ci => $"https://keycloak.test/admin/{ci.Arg<string>()}/console/");
    }

    /// <summary>The Postgres connection string, for direct database access in assertions.</summary>
    public string ConnectionString => _container.GetConnectionString();

    /// <summary>
    /// Starts Postgres, migrates both contexts, runs <see cref="SeedBeforeHostStartAsync"/>, starts the
    /// host and runs the scope level and level Admin seeders as startup would (hosted services are
    /// removed, so they would otherwise run before the tables exist).
    /// </summary>
    public async Task InitializeAsync()
    {
        await _container.StartAsync();

        await using (var auth = CreateAuthDbContext())
        {
            await auth.Database.MigrateAsync();
        }

        await using (var app = CreateAppDbContext())
        {
            await app.Database.MigrateAsync();
        }

        await SeedBeforeHostStartAsync();

        _ = Services;

        using var scope = Services.CreateScope();
        // GU-159: the app's other contexts (the audit module's) on the container too, as its startup would migrate them
        foreach (var migrator in scope.ServiceProvider.GetServices<IDatabaseMigrator>())
        {
            await migrator.MigrateAsync();
        }

        var seeders = scope.ServiceProvider.GetServices<IDataSeeder>().ToList();
        await seeders.OfType<GroundUp.Services.Scopes.ScopeLevelSeeder>().Single().SeedAsync();
        await seeders.OfType<GroundUp.Auth.Data.Postgres.Seeders.LevelAdminSeeder>().Single().SeedAsync();
    }

    /// <summary>
    /// Seeds data after the migrations and before the host starts. Settings belong here, not in a
    /// test: setting lookups are cached, so a value written after the first read is not seen.
    /// </summary>
    protected virtual Task SeedBeforeHostStartAsync() => Task.CompletedTask;

    /// <summary>Every log line the host writes, with its scopes (GU-123). Look lines up by correlation ID: test classes share the host.</summary>
    public CapturingLoggerProvider Logs { get; } = new();

    /// <summary>Adds or replaces services after the factory's own replacements.</summary>
    protected virtual void ConfigureTestServices(IServiceCollection services)
    {
    }

    /// <inheritdoc />
    public new async Task DisposeAsync()
    {
        await _container.DisposeAsync();
        await base.DisposeAsync();
    }

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("GroundUp:Auth:JwtSigningKey", TestSigningKey);
        builder.UseSetting("GroundUp:Auth:CleanupIntervalMinutes", "60");
        builder.UseSetting("GroundUp:Auth:TokenExpirationMinutes", "60");
        builder.UseSetting("GroundUp:Auth:AbsoluteSessionLifetimeMinutes", "480");
        builder.UseSetting("GroundUp:Auth:CookieSecure", "false"); // the test server is HTTP
        builder.UseSetting("GroundUp:Auth:StateCookieName", "AuthState");
        builder.UseSetting("GroundUp:Auth:CallbackPath", "/auth/callback");
        builder.UseSetting("GroundUp:Setup:Keycloak:AdminClientId", TestAdminClientId);
        // GU-123: a test host runs as Development, so it would load the app's development settings: no export to a local
        // dashboard and no log files from tests (GroundUp.Observability reads these keys)
        builder.UseSetting("OTEL_EXPORTER_OTLP_ENDPOINT", "");
        builder.UseSetting("GroundUp:Observability:LogFile", "");
        // Every context the app registers from its connection string (the audit module's) is on the container too, never a
        // database on the developer's machine (GU-159)
        builder.UseSetting("ConnectionStrings:DefaultConnection", ConnectionString);

        builder.ConfigureTestServices(services =>
        {
            // Hosted services (the data seeder runner among them) would run before the migrations
            services.RemoveAll<Microsoft.Extensions.Hosting.IHostedService>();

            // Both contexts on the container, with the interceptors as registered in production
            // EF Core 9 and later keep every AddDbContext configuration and apply them all (GU-159): remove the app's too, or
            // its interceptors run twice and its connection string comes back
            services.RemoveAll<DbContextOptions<TContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<TContext>>();
            services.RemoveAll<DbContextOptions<AuthDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<AuthDbContext>>();
            services.AddDbContext<TContext>((sp, options) =>
            {
                options.UseNpgsql(ConnectionString);
                options.AddInterceptors(sp.GetRequiredService<AuditableInterceptor>(), sp.GetRequiredService<SoftDeleteInterceptor>());
                // A module's interceptors for the app's context (GU-40), as AddGroundUpPostgres adds them
                options.AddInterceptors(sp.GetServices<ContextInterceptor<TContext>>().Select(i => i.Interceptor));
            });
            services.AddDbContext<AuthDbContext>((sp, options) =>
            {
                options.UseNpgsql(ConnectionString);
                options.AddInterceptors(sp.GetRequiredService<AuditableInterceptor>(), sp.GetRequiredService<SoftDeleteInterceptor>());
            });

            // The identity provider: mocks, and ID tokens checked against a test key
            services.RemoveAll<IIdentityProviderService>();
            services.AddSingleton(MockIdentityProviderService);
            services.RemoveAll<IIdentityProviderAdminService>();
            services.AddSingleton(MockIdentityProviderAdminService);
            services.RemoveAll<IIdTokenValidator>();
            services.AddSingleton<IIdTokenValidator, TestIdTokenValidator>();
            // GU-69: enterprise realms are created by a substitute; tests that need a real Keycloak use its own fixture
            services.RemoveAll<IIdentityProviderProvisioner>();
            services.AddSingleton(MockProvisioner);

            // The production unit of work over AuthDbContext (real transactions)
            services.RemoveAll<IUnitOfWork>();
            services.AddScoped<IUnitOfWork, AuthDbContextUnitOfWork>();
            services.AddHttpClient();

            // The setup wizard stores these as settings; tests do not run it
            services.PostConfigure<KeycloakOptions>(o =>
            {
                o.PublicBaseUrl = TestKeycloakPublicBaseUrl;
                o.SharedRealmName = TestKeycloakRealm;
                o.AppClientId = TestKeycloakClientId;
            });

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(TimeProvider);

            // GU-123: what reaches the logs, with the scopes around each line (Logs), from Information up whatever the
            // host's own levels (a rule for this provider wins over the general ones)
            services.AddSingleton<ILoggerProvider>(Logs);
            services.Configure<LoggerFilterOptions>(o => o.AddFilter<CapturingLoggerProvider>(null, LogLevel.Information));

            ConfigureTestServices(services);
        });
    }

    /// <summary>An <see cref="AuthDbContext"/> on the container, for direct database work in tests.</summary>
    public AuthDbContext CreateAuthDbContext()
        => new(new DbContextOptionsBuilder<AuthDbContext>().UseNpgsql(ConnectionString).Options);

    /// <summary>The application's context on the container, for direct database work in tests.</summary>
    public TContext CreateAppDbContext()
        => (TContext)Activator.CreateInstance(typeof(TContext), new DbContextOptionsBuilder<TContext>().UseNpgsql(ConnectionString).Options)!;

    /// <summary>An HTTP client on the test server that sends cookies the test sets.</summary>
    public HttpClient CreateAuthClient()
        => new(Server.CreateHandler()) { BaseAddress = new Uri("http://localhost") };

    /// <summary>A token the host accepts (bearer or cookie).</summary>
    /// <param name="userId">The user (<c>sub</c>).</param>
    /// <param name="tenantId">The organization (<c>tid</c>); null for no organization.</param>
    /// <param name="email">The <c>email</c> claim.</param>
    /// <param name="additionalClaims">More claims, for example <c>scp</c>.</param>
    public string GenerateTestToken(Guid userId, Guid? tenantId = null, string email = "test@example.com", IEnumerable<Claim>? additionalClaims = null)
    {
        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestSigningKey)), SecurityAlgorithms.HmacSha256);
        var claims = new List<Claim>
        {
            new("sub", userId.ToString()),
            new("email", email),
            new("iat", DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64)
        };
        if (tenantId.HasValue)
        {
            claims.Add(new Claim("tid", tenantId.Value.ToString()));
        }

        if (additionalClaims is not null)
        {
            claims.AddRange(additionalClaims);
        }

        var token = new JwtSecurityToken("GroundUp", "GroundUp", claims, expires: DateTime.UtcNow.AddMinutes(60), signingCredentials: credentials);

        // The token service rejects tokens without a kid; "default" is the configuration-backed key's id
        token.Header["kid"] = "default";
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>An identity provider ID token that <see cref="TestIdTokenValidator"/> accepts.</summary>
    /// <param name="sub">The identity provider's user id.</param>
    /// <param name="nonce">The nonce of the sign-in.</param>
    /// <param name="email">The <c>email</c> claim.</param>
    /// <param name="authTime">The optional <c>auth_time</c> (when the user last authenticated).</param>
    public static string GenerateFakeIdToken(string sub, string nonce, string email = "user@example.com", DateTimeOffset? authTime = null)
    {
        var claims = new List<Claim> { new("sub", sub), new("nonce", nonce), new("email", email), new("name", "Test User") };
        if (authTime is { } t)
        {
            claims.Add(new Claim("auth_time", t.ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64));
        }

        var credentials = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestIdTokenValidator.SigningKey)), SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(TestIdTokenValidator.Issuer, TestIdTokenValidator.Audience, claims, expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>A random state token in the format sign-in flows use.</summary>
    public static string GenerateStateToken() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    /// <summary>A random nonce in the format sign-in flows use.</summary>
    public static string GenerateNonce() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    /// <summary>A PKCE code verifier (43 URL-safe characters).</summary>
    public static string GenerateCodeVerifier() => Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(32));

    private static IIdentityProviderAdminService CreateAdminServiceMock()
    {
        var mock = Substitute.For<IIdentityProviderAdminService>();
        mock.FindUserByEmailAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<GroundUp.Auth.Core.Dtos.IdentityProviderUserDto?>.Ok(null));
        return mock;
    }
}
