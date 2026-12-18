using System.Net;
using FluentAssertions;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// GU-69 in the sample: the enterprise organization endpoints are wired (Project Tracker registers the auth module
/// with Keycloak; the factory's realm provisioner is a substitute). The behaviour is the framework's
/// EnterpriseOrganizationsApiTests.
/// </summary>
[Collection("Auth")]
public sealed class EnterpriseOrganizationApiTests : OrganizationApiTestBase
{
    public EnterpriseOrganizationApiTests(ProjectTrackerAuthFactory fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task AnOrganizationAdmin_WhoIsNotASystemAdmin_IsToldCreationIsNotForThem()
    {
        var org = await SeedOrganizationAsync();

        var options = await SendAsync(HttpMethod.Get, "/api/organizations/enterprise/creation", org.AdminToken);
        var create = await SendAsync(HttpMethod.Post, "/api/organizations/enterprise", org.AdminToken,
            new { name = "Acme", slug = $"acme-{org.Suffix}", firstAdminEmail = "admin@acme.example" });

        options.StatusCode.Should().Be(HttpStatusCode.OK);
        var data = await DataAsync(options);
        data.GetProperty("allowed").GetBoolean().Should().BeFalse();
        data.GetProperty("reasonCode").GetString().Should().Be("SYSTEM_ADMIN_REQUIRED");
        create.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(create)).Should().Be("SYSTEM_ADMIN_REQUIRED");
    }
}
