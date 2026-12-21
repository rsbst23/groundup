using GroundUp.Auth.Core;
using GroundUp.Data.Abstractions;

namespace ProjectTracker.Api.Data;

/// <summary>
/// Project Tracker's own System-level choices among GroundUp's settings, in every environment (see <see cref="Values"/>).
/// Each is written only when the System level has no value or an empty one; a value an admin set is kept.
/// <list type="bullet">
/// <item><c>auth.enterprise.creation</c> = <c>verified-users</c> (GU-69 part 3): a company creates its own enterprise
/// organization from the Session page, with no staff involved. GroundUp's default stays <c>system-admins</c>, since
/// each organization costs a Keycloak realm and each application decides.</item>
/// </list>
/// </summary>
public sealed class ProjectTrackerSettingsSeeder : IDataSeeder
{
    /// <summary>The setting keys and the System-level values this seeder writes.</summary>
    public static readonly IReadOnlyList<(string Key, string Value)> Values =
    [
        (EnterpriseSettingKeys.Creation, EnterpriseSettingKeys.CreationVerifiedUsers),
    ];

    private readonly ProjectTrackerDbContext _dbContext;
    private readonly ILogger<ProjectTrackerSettingsSeeder> _logger;

    /// <summary>
    /// Initializes a new instance of <see cref="ProjectTrackerSettingsSeeder"/>.
    /// </summary>
    public ProjectTrackerSettingsSeeder(ProjectTrackerDbContext dbContext, ILogger<ProjectTrackerSettingsSeeder> logger)
    {
        _dbContext = dbContext;
        _logger = logger;
    }

    /// <inheritdoc />
    /// <remarks>After the auth settings (30) and the sample's settings levels (100).</remarks>
    public int Order => 105;

    /// <inheritdoc />
    public Task SeedAsync(CancellationToken cancellationToken = default)
        => SystemSettingSeeding.SeedAsync(_dbContext, Values, _logger, "Project Tracker", cancellationToken);
}
