using System.Net;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Core;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-103 task 3: writing Allow and Deny on policies through <c>/api/policies</c>, the escalation
/// guard for lifted Denies, and members feeling an effect change on their next request.
/// </summary>
[Collection("AuthFlow")]
public sealed class PolicyEffectsApiTests : AdminApiTestBase
{
    public PolicyEffectsApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    [Fact]
    public async Task Create_WithDeniedKeys_DetailAndListShowEffects()
    {
        var org = await SeedOrganizationAsync();
        await EnsurePermissionAsync(PermissionKeysAuth.MembersRead);
        await EnsurePermissionAsync(PermissionKeysAuth.InvitationsCreate);

        var created = await SendAsync(HttpMethod.Post, "/api/policies", org.AdminToken, new
        {
            name = "Limited",
            permissionKeys = new[] { PermissionKeysAuth.MembersRead },
            deniedPermissionKeys = new[] { PermissionKeysAuth.InvitationsCreate }
        });

        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        Effects(await DataAsync(created)).Should().BeEquivalentTo(new Dictionary<string, string>
        {
            [PermissionKeysAuth.MembersRead] = "Allow",
            [PermissionKeysAuth.InvitationsCreate] = "Deny"
        });

        var row = (await DataAsync(await SendAsync(HttpMethod.Get, "/api/policies?searchTerm=Limited", org.AdminToken)))
            .GetProperty("items").EnumerateArray().Single();
        row.GetProperty("permissionKeys").EnumerateArray().Select(k => k.GetString()).Should().Equal(PermissionKeysAuth.MembersRead);
        row.GetProperty("deniedPermissionKeys").EnumerateArray().Select(k => k.GetString()).Should().Equal(PermissionKeysAuth.InvitationsCreate);
    }

    [Fact]
    public async Task SetPermissions_BothListsAndAnEffectChange_Saved()
    {
        var org = await SeedOrganizationAsync();
        await EnsurePermissionAsync(PermissionKeysAuth.MembersRead);
        await EnsurePermissionAsync(PermissionKeysAuth.InvitationsCreate);
        var policyId = await CreatePolicyAsync(org, "Flip", PermissionKeysAuth.MembersRead, PermissionKeysAuth.InvitationsCreate);

        var response = await SendAsync(HttpMethod.Put, $"/api/policies/{policyId}/permissions", org.AdminToken, new
        {
            permissionKeys = new[] { PermissionKeysAuth.MembersRead },
            deniedPermissionKeys = new[] { PermissionKeysAuth.InvitationsCreate }
        });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var detail = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/policies/{policyId}", org.AdminToken));
        Effects(detail)[PermissionKeysAuth.InvitationsCreate].Should().Be("Deny");
    }

    [Fact]
    public async Task SetPermissions_KeyInBothLists_400()
    {
        var org = await SeedOrganizationAsync();
        await EnsurePermissionAsync(PermissionKeysAuth.MembersRead);
        var policyId = await CreatePolicyAsync(org, "Both");

        var response = await SendAsync(HttpMethod.Put, $"/api/policies/{policyId}/permissions", org.AdminToken, new
        {
            permissionKeys = new[] { PermissionKeysAuth.MembersRead },
            deniedPermissionKeys = new[] { PermissionKeysAuth.MembersRead }
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorsAsync(response)).Should().Contain($"The permission '{PermissionKeysAuth.MembersRead}' cannot be both allowed and denied.");
    }

    [Fact]
    public async Task SetPermissions_OldBodyWithoutDeniedKeys_StillWorks()
    {
        var org = await SeedOrganizationAsync();
        await EnsurePermissionAsync(PermissionKeysAuth.MembersRead);
        var policyId = await CreatePolicyAsync(org, "Old");

        var response = await SendAsync(HttpMethod.Put, $"/api/policies/{policyId}/permissions", org.AdminToken,
            new { permissionKeys = new[] { PermissionKeysAuth.MembersRead } });

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        Effects(await DataAsync(response)).Should().ContainKey(PermissionKeysAuth.MembersRead).WhoseValue.Should().Be("Allow");
    }

    [Fact]
    public async Task Member_LosesAPermissionWhenItsEffectTurnsToDeny()
    {
        var org = await SeedOrganizationAsync();
        await EnsurePermissionAsync(PermissionKeysAuth.MembersRead);
        var roleId = await SeedRoleAsync(org.TenantId, "Viewer");
        await AssignRoleToUserAsync(org.MemberId, roleId, org.TenantId);
        var policyId = await CreatePolicyAsync(org, "Viewers", PermissionKeysAuth.MembersRead);
        (await SendAsync(HttpMethod.Post, $"/api/roles/{roleId}/policies/{policyId}", org.AdminToken)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await SendAsync(HttpMethod.Get, "/api/members", org.MemberToken)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await SendAsync(HttpMethod.Put, $"/api/policies/{policyId}/permissions", org.AdminToken,
            new { permissionKeys = Array.Empty<string>(), deniedPermissionKeys = new[] { PermissionKeysAuth.MembersRead } }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var refused = await SendAsync(HttpMethod.Get, "/api/members", org.MemberToken);
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden, "the same token sees the Deny");
        (await ErrorCodeAsync(refused)).Should().Be("PERMISSION_REQUIRED");
    }

    [Fact]
    public async Task Writer_AddsADenyOfAKeyTheyLack_Allowed_ButCannotRemoveIt()
    {
        var org = await SeedOrganizationAsync();
        await EnsurePermissionAsync(PermissionKeysAuth.MembersDelete);
        await GrantPermissionsAsync(org, org.MemberId, PermissionKeysAuth.PoliciesUpdate, PermissionKeysAuth.PermissionsRead);
        var policyId = await CreatePolicyAsync(org, "Guarded");

        var addDeny = await SendAsync(HttpMethod.Put, $"/api/policies/{policyId}/permissions", org.MemberToken,
            new { permissionKeys = Array.Empty<string>(), deniedPermissionKeys = new[] { PermissionKeysAuth.MembersDelete } });
        addDeny.StatusCode.Should().Be(HttpStatusCode.OK, "a Deny restricts and needs no hold");

        var liftDeny = await SendAsync(HttpMethod.Put, $"/api/policies/{policyId}/permissions", org.MemberToken,
            new { permissionKeys = Array.Empty<string>() });
        liftDeny.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(liftDeny)).Should().Be(AuthErrorCodes.PermissionNotHeld);
        (await ErrorsAsync(liftDeny)).Should().Equal(PermissionKeysAuth.MembersDelete);

        // The TenantAdmin holds everything and can lift it
        (await SendAsync(HttpMethod.Put, $"/api/policies/{policyId}/permissions", org.AdminToken,
            new { permissionKeys = Array.Empty<string>() })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private async Task<Guid> CreatePolicyAsync(Organization org, string name, params string[] keys)
    {
        var response = await SendAsync(HttpMethod.Post, "/api/policies", org.AdminToken, new { name, permissionKeys = keys });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetProperty("id").GetGuid();
    }

    private static Dictionary<string, string> Effects(JsonElement policy)
        => policy.GetProperty("permissions").EnumerateArray().ToDictionary(
            p => p.GetProperty("key").GetString()!,
            p => p.GetProperty("effect").ValueKind == JsonValueKind.Number
                ? (p.GetProperty("effect").GetInt32() == 0 ? "Allow" : "Deny")
                : p.GetProperty("effect").GetString()!);
}
