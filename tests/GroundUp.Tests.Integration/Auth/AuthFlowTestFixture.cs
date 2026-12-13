using GroundUp.Auth.Tests.Common.Fixtures;
using GroundUp.Core.Scopes;
using GroundUp.Tests.Host.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// The framework's auth integration fixture: the test host (<c>GroundUp.Tests.Host</c>, GU-115) on the
/// shared <see cref="GroundUpAuthWebApplicationFactory{TEntryPoint, TContext}"/>, plus what these tests
/// need: the System and Tenant levels with the test ids (<see cref="Scopes.TestLevels"/>), the default
/// domain and the invitation accept page as settings, and captured invitation emails.
/// </summary>
public class AuthFlowTestFixture : GroundUpAuthWebApplicationFactory<GroundUp.Tests.Host.Program, HostDbContext>
{
    /// <summary>The <c>auth.invitations.accept-url</c> value seeded for tests.</summary>
    public const string TestInvitationAcceptUrl = "https://app.test/invite/{token}?org={tenantSlug}";

    /// <summary>The default domain used for host-based tenant resolution in tests.</summary>
    public const string TestDefaultDomain = "testapp.local";

    /// <summary>Every invitation email the app sent, in order.</summary>
    public CapturingInvitationEmailSender InvitationEmails { get; } = new();

    /// <summary>
    /// The levels with the test ids, then the default domain (so the host resolver finds subdomains)
    /// and the invitation accept page, before any request reads them. Derived fixtures call this first.
    /// </summary>
    protected override async Task SeedBeforeHostStartAsync()
    {
        await SeedSystemSettingAsync(
            ConnectionString,
            "auth.application.default-domain",
            TestDefaultDomain,
            "Default Domain",
            "The default domain for host-based tenant resolution");

        // {tenantSlug} included so tests can check both placeholders
        await SeedSystemSettingAsync(
            ConnectionString,
            GroundUp.Auth.Core.InvitationSettingKeys.AcceptUrl,
            TestInvitationAcceptUrl,
            "Invitation Accept URL",
            "The client app's invitation accept page");
    }

    /// <inheritdoc />
    protected override void ConfigureTestServices(IServiceCollection services)
    {
        // Capture invitation emails so tests can read the link (and its token)
        services.RemoveAll<GroundUp.Auth.Services.Invitations.IInvitationEmailSender>();
        services.AddSingleton<GroundUp.Auth.Services.Invitations.IInvitationEmailSender>(InvitationEmails);
    }

    /// <summary>
    /// Seeds a string setting at the System level, creating the System and Tenant levels (with the test
    /// ids) and the definition if needed. Only before the host starts: setting lookups are cached.
    /// </summary>
    protected static async Task SeedSystemSettingAsync(
        string connectionString,
        string settingKey,
        string value,
        string displayName,
        string description)
    {
        var options = new DbContextOptionsBuilder<HostDbContext>().UseNpgsql(connectionString).Options;
        await using var dbContext = new HostDbContext(options);

        await GroundUp.Tests.Integration.Scopes.TestLevels.EnsureAsync(dbContext);
        var systemLevel = await dbContext.Set<GroundUp.Core.Entities.Scopes.ScopeLevel>()
            .SingleAsync(l => l.Key == ScopeLevelKeys.System);

        var definition = await dbContext.Set<GroundUp.Core.Entities.Settings.SettingDefinition>()
            .FirstOrDefaultAsync(d => d.Key == settingKey);
        if (definition is null)
        {
            definition = new GroundUp.Core.Entities.Settings.SettingDefinition
            {
                Key = settingKey,
                DataType = GroundUp.Core.Enums.SettingDataType.String,
                DefaultValue = null,
                DisplayName = displayName,
                Description = description,
                DisplayOrder = 0,
                IsVisible = true,
                CreatedAt = DateTime.UtcNow
            };
            dbContext.Set<GroundUp.Core.Entities.Settings.SettingDefinition>().Add(definition);
            dbContext.Set<GroundUp.Core.Entities.Settings.SettingDefinitionLevel>().Add(new GroundUp.Core.Entities.Settings.SettingDefinitionLevel
            {
                SettingDefinitionId = definition.Id,
                LevelId = systemLevel.Id
            });
            await dbContext.SaveChangesAsync();
        }

        var exists = await dbContext.Set<GroundUp.Core.Entities.Settings.SettingValue>()
            .AnyAsync(v => v.SettingDefinitionId == definition.Id && v.LevelId == systemLevel.Id && v.ScopeId == ScopeIds.System);
        if (!exists)
        {
            dbContext.Set<GroundUp.Core.Entities.Settings.SettingValue>().Add(new GroundUp.Core.Entities.Settings.SettingValue
            {
                SettingDefinitionId = definition.Id,
                LevelId = systemLevel.Id,
                ScopeId = ScopeIds.System,
                Value = value,
                CreatedAt = DateTime.UtcNow
            });
            await dbContext.SaveChangesAsync();
        }
    }
}
