using GroundUp.Auth.Core;
using GroundUp.Data.Abstractions;
using ProjectTracker.Api.Data;

namespace ProjectTracker.Api.Dev;

/// <summary>
/// Development only: System-level values the local stack needs, so nothing has to be set by hand
/// (see <see cref="Defaults"/>). Each is written only when the System level has no value or an empty one;
/// any other value is kept.
/// <list type="bullet">
/// <item><c>auth.invitations.accept-url</c> (GU-90): the sample web app's accept page.</item>
/// <item><c>auth.application.public-url</c> (GU-69): the web app's address, from which each enterprise
/// organization's own address (<c>acme.localhost:5173</c>) is made.</item>
/// <item><c>auth.enterprise.password-min-length</c> 8 (GU-69): enterprise realms accept the dev password
/// <c>!Password1</c>; the shipped default is 15.</item>
/// <item><c>auth.session.token-lifetime-minutes</c> 120 (GU-69): the setting's maximum, so a dev session
/// (and an enterprise realm's idle timeout) is not cut short while testing.</item>
/// <item><c>auth.enterprise.max-per-creator</c> 50 (GU-69 part 3): the same test person creates an enterprise organization
/// on every run of the walkthrough, up to the dev <c>auth.enterprise.max-organizations</c>; the shipped default is 1.</item>
/// </list>
/// <para>
/// Writes through <see cref="SystemSettingSeeding"/>. Runs after the auth module defines the settings.
/// </para>
/// </summary>
public sealed class DevSettingsSeeder : IDataSeeder
{
    /// <summary>The sample web app's accept page on the Vite dev server's default port.</summary>
    public const string AcceptUrl = "http://localhost:5173/invite/{token}";

    /// <summary>The sample web app on the Vite dev server's default port.</summary>
    public const string PublicUrl = "http://localhost:5173";

    /// <summary>The setting keys and the System-level values this seeder writes.</summary>
    public static readonly IReadOnlyList<(string Key, string Value)> Defaults =
    [
        (InvitationSettingKeys.AcceptUrl, AcceptUrl),
        (EnterpriseSettingKeys.PublicUrl, PublicUrl),
        (EnterpriseSettingKeys.PasswordMinLength, "8"),
        (SessionSettingKeys.TokenLifetimeMinutes, "120"),
        (EnterpriseSettingKeys.MaxPerCreator, "50"),
    ];

    private readonly ProjectTrackerDbContext _dbContext;
    private readonly ILogger<DevSettingsSeeder> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="DevSettingsSeeder"/>.
    /// </summary>
    public DevSettingsSeeder(ProjectTrackerDbContext dbContext, ILogger<DevSettingsSeeder> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    /// <inheritdoc />
    /// <remarks>After the auth settings (30) and the sample's settings levels (100).</remarks>
    public int Order => 110;

    /// <inheritdoc />
    public Task SeedAsync(CancellationToken cancellationToken = default)
        => SystemSettingSeeding.SeedAsync(_dbContext, Defaults, _logger, "Development", cancellationToken);
}
