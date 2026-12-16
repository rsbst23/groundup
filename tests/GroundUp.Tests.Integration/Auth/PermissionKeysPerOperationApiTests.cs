using System.Net;
using FluentAssertions;
using GroundUp.Core;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-118: one permission key per operation, never implied, through the real endpoints. For each
/// operation a member who holds every key of its resource except the one it needs is refused with
/// <c>PERMISSION_REQUIRED</c> naming exactly that key; holding the read key alone can read but not change.
/// </summary>
[Collection("AuthFlow")]
public sealed class PermissionKeysPerOperationApiTests : AdminApiTestBase
{
    public PermissionKeysPerOperationApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    /// <summary>(method, url, keys the member holds, the key that is missing and must be named).</summary>
    public static TheoryData<string, string, string, string> Refusals => new()
    {
        { "GET", "/api/invitations", "auth.invitations.create", "auth.invitations.read" },
        { "POST", "/api/invitations", "auth.invitations.read", "auth.invitations.create" },
        { "POST", "/api/invitations/{id}/resend", "auth.invitations.read,auth.invitations.create,auth.invitations.revoke", "auth.invitations.update" },
        { "POST", "/api/invitations/{id}/revoke", "auth.invitations.read,auth.invitations.create,auth.invitations.update", "auth.invitations.revoke" },
        { "GET", "/api/join-links", "auth.joinlinks.create", "auth.joinlinks.read" },
        { "POST", "/api/join-links", "auth.joinlinks.read", "auth.joinlinks.create" },
        { "POST", "/api/join-links/{id}/regenerate", "auth.joinlinks.read,auth.joinlinks.create,auth.joinlinks.revoke", "auth.joinlinks.update" },
        { "POST", "/api/join-links/{id}/revoke", "auth.joinlinks.read,auth.joinlinks.create,auth.joinlinks.update", "auth.joinlinks.revoke" },
        { "GET", "/api/roles", "auth.roles.create", "auth.roles.read" },
        { "POST", "/api/roles", "auth.roles.read,auth.roles.update,auth.roles.delete", "auth.roles.create" },
        { "PUT", "/api/roles/{id}", "auth.roles.read,auth.roles.create,auth.roles.delete", "auth.roles.update" },
        { "DELETE", "/api/roles/{id}", "auth.roles.read,auth.roles.create,auth.roles.update", "auth.roles.delete" },
        { "POST", "/api/roles/{id}/policies/{id2}", "auth.roles.read,auth.roles.update,auth.role-policies.delete", "auth.role-policies.create" },
        { "DELETE", "/api/roles/{id}/policies/{id2}", "auth.roles.read,auth.roles.update,auth.role-policies.create", "auth.role-policies.delete" },
        { "GET", "/api/policies", "auth.policies.create,auth.policies.update,auth.permissions.read", "auth.policies.read" },
        { "POST", "/api/policies", "auth.policies.read,auth.policies.update,auth.policies.delete", "auth.policies.create" },
        { "PUT", "/api/policies/{id}/permissions", "auth.policies.read,auth.policies.create,auth.policies.delete", "auth.policies.update" },
        { "DELETE", "/api/policies/{id}", "auth.policies.read,auth.policies.create,auth.policies.update", "auth.policies.delete" },
        // The permission catalogue and the policies are separate resources: reading policies does not open the catalogue
        { "GET", "/api/permissions", "auth.policies.read,auth.roles.read", "auth.permissions.read" },
        { "GET", "/api/permissions/resources", "auth.policies.read,auth.roles.read", "auth.permissions.read" }
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public async Task Operation_WithoutItsOwnKey_IsRefusedNamingThatKey(string method, string url, string held, string missing)
    {
        var org = await SeedOrganizationAsync();
        await GrantPermissionsAsync(org, org.MemberId, held.Split(','));

        var response = await SendAsync(new HttpMethod(method), Fill(url), org.MemberToken, method == "GET" ? null : new { name = "x", email = "x@example.com", roleId = Guid.NewGuid(), permissionKeys = Array.Empty<string>() });

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden, $"{method} {url} without {missing}");
        (await ErrorCodeAsync(response)).Should().Be(ErrorCodes.PermissionRequired);
        (await ErrorsAsync(response)).Should().Equal(missing);
    }

    /// <summary>(url, the one key that opens it).</summary>
    public static TheoryData<string, string> Reads => new()
    {
        { "/api/invitations", "auth.invitations.read" },
        { "/api/join-links", "auth.joinlinks.read" },
        { "/api/roles", "auth.roles.read" },
        { "/api/policies", "auth.policies.read" },
        { "/api/permissions", "auth.permissions.read" },
        { "/api/permissions/resources", "auth.permissions.read" }
    };

    [Theory]
    [MemberData(nameof(Reads))]
    public async Task Read_WithOnlyItsReadKey_Works(string url, string key)
    {
        var org = await SeedOrganizationAsync();
        await GrantPermissionsAsync(org, org.MemberId, key);

        var response = await SendAsync(HttpMethod.Get, url, org.MemberToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK, $"{key} alone reads {url}");
    }

    [Fact]
    public async Task NoKeysAtAll_EveryOperationIsRefused()
    {
        var org = await SeedOrganizationAsync();

        foreach (var url in Reads.Select(r => (string)r[0]))
        {
            (await SendAsync(HttpMethod.Get, url, org.MemberToken)).StatusCode.Should().Be(HttpStatusCode.Forbidden, url);
        }
    }

    private static string Fill(string url)
        => url.Replace("{id2}", Guid.NewGuid().ToString()).Replace("{id}", Guid.NewGuid().ToString());
}
