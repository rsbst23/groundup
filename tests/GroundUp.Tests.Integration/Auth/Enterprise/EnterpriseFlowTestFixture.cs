namespace GroundUp.Tests.Integration.Auth.Enterprise;

/// <summary>
/// The enterprise organization tests' fixture (GU-69): its own database, the public URL on the default domain, and
/// an invitation accept page on that public URL, so first-admin links move to the organization's host. The realm
/// provisioner is the factory's substitute.
/// </summary>
public sealed class EnterpriseFlowTestFixture : AuthFlowTestFixture
{
    /// <summary>The shared host's address (<c>auth.application.public-url</c>).</summary>
    public const string PublicUrl = "https://" + TestDefaultDomain;

    /// <summary>The accept page on the public URL.</summary>
    public const string AcceptUrl = PublicUrl + "/invite/{token}";

    /// <inheritdoc />
    protected override async Task SeedBeforeHostStartAsync()
    {
        // Before the base: it only adds a setting that has no value yet
        await SeedSystemSettingAsync(ConnectionString, GroundUp.Auth.Core.InvitationSettingKeys.AcceptUrl, AcceptUrl,
            "Invitation Accept URL", "The client app's invitation accept page");
        await SeedSystemSettingAsync(ConnectionString, GroundUp.Auth.Core.EnterpriseSettingKeys.PublicUrl, PublicUrl,
            "Public URL", "The shared host's address");
        await base.SeedBeforeHostStartAsync();
    }
}

/// <summary>The collection of the enterprise organization tests: one host, the tests one after another.</summary>
[CollectionDefinition("AuthEnterprise")]
public sealed class EnterpriseFlowCollection : ICollectionFixture<EnterpriseFlowTestFixture>
{
}
