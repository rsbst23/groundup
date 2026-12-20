using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GroundUp.Auth.Services;

/// <summary>
/// Startup checks on the auth cookie configuration.
/// <list type="bullet">
///   <item><see cref="AuthOptions.CookieSecure"/> = <c>false</c> outside the Development environment
///   stops the application: auth cookies would travel over plain HTTP. In Development it logs a warning.</item>
///   <item>A single-label <c>auth.application.default-domain</c> (for example <c>localhost</c>) logs a
///   warning: browsers refuse a cookie whose Domain is a single label on subdomain hosts, so
///   <see cref="AuthCookieWriter"/> writes host-only cookies and each subdomain signs in on its own.
///   Use a two-part domain such as <c>example.test</c> to share the cookie across subdomains.</item>
///   <item>The enterprise host's cookie names (GU-69 part 2) must be set and differ from the shared ones and from
///   each other, or the two sessions would read each other's cookies: the application stops.</item>
/// </list>
/// </summary>
public sealed class AuthCookieStartupValidator : IHostedService
{
    private const string DefaultDomainSettingKey = "auth.application.default-domain";

    private readonly IOptions<AuthOptions> _options;
    private readonly IHostEnvironment _environment;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AuthCookieStartupValidator> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="AuthCookieStartupValidator"/>.
    /// </summary>
    /// <param name="options">Auth options holding the cookie settings.</param>
    /// <param name="environment">The hosting environment.</param>
    /// <param name="scopeFactory">Creates a scope for reading settings.</param>
    /// <param name="logger">Logger for warnings.</param>
    public AuthCookieStartupValidator(
        IOptions<AuthOptions> options,
        IHostEnvironment environment,
        IServiceScopeFactory scopeFactory,
        ILogger<AuthCookieStartupValidator> logger)
    {
        _options = options;
        _environment = environment;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">
    /// <see cref="AuthOptions.CookieSecure"/> is <c>false</c> outside the Development environment.
    /// </exception>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        ValidateCookieNames(_options.Value);

        if (!_options.Value.CookieSecure)
        {
            if (!_environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    $"GroundUp:Auth:CookieSecure is false in the '{_environment.EnvironmentName}' environment. " +
                    "Auth cookies must be sent over HTTPS only. CookieSecure=false is allowed in Development only.");
            }

            _logger.LogWarning(
                "GroundUp:Auth:CookieSecure is false. Auth cookies can travel over plain HTTP. This is allowed in Development only.");
        }

        await WarnOnSingleLabelDomainAsync(cancellationToken);
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    /// <summary>
    /// Checks that the four sign-in cookie names are set and all different (case-insensitive, as browsers compare
    /// them case-sensitively but a typo in case is still a mistake).
    /// </summary>
    /// <param name="options">The auth options.</param>
    /// <exception cref="InvalidOperationException">A name is empty or two names are the same.</exception>
    public static void ValidateCookieNames(AuthOptions options)
    {
        string?[] names = [options.CookieName, options.IdTokenCookieName, options.EnterpriseCookieName, options.EnterpriseIdTokenCookieName];
        if (names.Any(string.IsNullOrWhiteSpace)
            || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
        {
            throw new InvalidOperationException(
                "GroundUp:Auth:CookieName, IdTokenCookieName, EnterpriseCookieName and EnterpriseIdTokenCookieName must all be set " +
                "and all different: an enterprise organization's host keeps its sign-in cookies apart from the shared ones.");
        }
    }

    /// <summary>
    /// True when <paramref name="domain"/> is non-empty and has no dot (for example <c>localhost</c>).
    /// </summary>
    /// <param name="domain">The configured default domain.</param>
    public static bool IsSingleLabelDomain(string? domain)
    {
        var trimmed = domain?.Trim().Trim('.');
        return !string.IsNullOrEmpty(trimmed) && !trimmed.Contains('.', StringComparison.Ordinal);
    }

    private async Task WarnOnSingleLabelDomainAsync(CancellationToken cancellationToken)
    {
        string? domain;
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var settings = scope.ServiceProvider.GetService<ISettingsService>();
            if (settings is null)
            {
                return;
            }

            var result = await settings.GetAsync<string>(DefaultDomainSettingKey, cancellationToken);
            domain = result.Success ? result.Data : null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // The database may not be ready yet (first run, setup mode). The check is advisory.
            _logger.LogDebug(ex, "Could not read {SettingKey} at startup; skipping the cookie domain check.", DefaultDomainSettingKey);
            return;
        }

        if (IsSingleLabelDomain(domain))
        {
            _logger.LogWarning(
                "auth.application.default-domain is the single-label domain '{Domain}'. Browsers refuse such a cookie " +
                "Domain on subdomain hosts (for example tenant.{Domain}), so auth cookies are host-only and each subdomain " +
                "signs in on its own. Use a domain with at least two labels, such as example.test, to share the cookie.",
                domain,
                domain);
        }
    }
}
