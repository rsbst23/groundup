using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GroundUp.Auth.Api.Middleware;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Entities.Scopes;
using GroundUp.Core.Entities.Settings;
using GroundUp.Core.Enums;
using GroundUp.Core.Scopes;
using GroundUp.Data.Postgres;
using GroundUp.Services.Settings;
using GroundUp.Tests.Integration.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GroundUp.Tests.Integration.Auth;

/// <summary>
/// GU-91 task 2 through the sample app: an empty value clears the value so the scope inherits, values
/// of the wrong type are refused, a scope of another level is refused, and deleting a workspace
/// removes its setting values.
/// </summary>
[Collection("AuthFlow")]
public sealed class SettingsWriteChecksApiTests : AdminApiTestBase, IAsyncLifetime
{
    private const string Key = "test.settings.write-checks";
    private const string Header = RequestScopeResolutionMiddleware.HeaderName;

    public SettingsWriteChecksApiTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    public async Task InitializeAsync()
    {
        using var scope = Fixture.Services.CreateScope();
        var ensured = await ActivatorUtilities.CreateInstance<SettingsService>(scope.ServiceProvider, new AllowAllSettingsAuthorizer())
            .EnsureDefinitionAsync(new EnsureSettingDefinitionRequest(
                Key, SettingDataType.Int, "1", "Write checks probe", null, null,
                "test.settings", "Test settings", [ScopeLevelKeys.System, ScopeLevelKeys.Tenant, "workspace"],
                MinValue: "0", MaxValue: "100"));
        ensured.Success.Should().BeTrue(ensured.Message);
    }

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task Put_EmptyValue_ClearsItAndTheTenantInheritsTheDefault()
    {
        var org = await SeedOrganizationAsync();
        (await PutAsync(org, TenantLevel, org.TenantId, "42")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync(org)).Should().Be(42);

        var cleared = await PutAsync(org, TenantLevel, org.TenantId, "");

        cleared.StatusCode.Should().Be(HttpStatusCode.OK, await cleared.Content.ReadAsStringAsync());
        (await CountAsync(org.TenantId)).Should().Be(0);
        (await ReadAsync(org)).Should().Be(1, "the default applies again");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("1.5")]
    [InlineData("101")]
    public async Task Put_NotAWholeNumberInRange_BadRequestNothingStored(string value)
    {
        var org = await SeedOrganizationAsync();

        var response = await PutAsync(org, TenantLevel, org.TenantId, value);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CountAsync(org.TenantId)).Should().Be(0);
    }

    [Fact]
    public async Task Put_AWorkspaceIdAtTheTenantLevel_Refused()
    {
        // The scope's level does not know it: with the auth module the authorizer finds no chain (403)
        var org = await SeedOrganizationAsync();
        var workspaceId = await CreateWorkspaceAsync(org);

        var response = await PutAsync(org, TenantLevel, workspaceId, "5");

        response.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
        (await CountAsync(workspaceId)).Should().Be(0);
    }

    [Fact]
    public async Task DeleteWorkspace_RemovesItsSettingValues()
    {
        var org = await SeedOrganizationAsync();
        var workspaceId = await CreateWorkspaceAsync(org);
        var workspaceLevel = await WorkspaceLevelAsync();
        var put = await PutAsync(org, workspaceLevel, workspaceId, "7", $"workspace:{workspaceId}");
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        (await CountAsync(workspaceId)).Should().Be(1);

        var deleted = await SendAsync(HttpMethod.Delete, $"/api/workspaces/{workspaceId}", org.AdminToken);

        deleted.StatusCode.Should().Be(HttpStatusCode.OK, await deleted.Content.ReadAsStringAsync());
        (await CountAsync(workspaceId)).Should().Be(0);
    }

    // ── Helpers ───────────────────────────────────────────────────

    private static Guid TenantLevel => TestLevels.TenantId;

    private Task<HttpResponseMessage> PutAsync(Organization org, Guid levelId, Guid scopeId, string value, string? scope = null)
    {
        var request = CreateBearerRequest(HttpMethod.Put, $"/api/settings/{Key}", org.AdminToken);
        request.Headers.Add(Header, scope ?? $"tenant:{org.TenantId}");
        request.Content = JsonContent.Create(new SetSettingValueDto(value, levelId, scopeId));
        return Client.SendAsync(request);
    }

    private async Task<int> ReadAsync(Organization org)
    {
        var request = CreateBearerRequest(HttpMethod.Get, $"/api/settings/{Key}", org.AdminToken);
        request.Headers.Add(Header, $"tenant:{org.TenantId}");
        var response = await Client.SendAsync(request);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response)).GetInt32();
    }

    private async Task<int> CountAsync(Guid scopeId)
    {
        using var scope = Fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GroundUpDbContext>();
        return await db.Set<SettingValue>().CountAsync(v => v.ScopeId == scopeId && v.SettingDefinition.Key == Key);
    }

    private async Task<Guid> CreateWorkspaceAsync(Organization org)
    {
        var created = await SendAsync(HttpMethod.Post, "/api/workspaces", org.AdminToken, new { name = $"Checks {org.Suffix}" });
        created.StatusCode.Should().Be(HttpStatusCode.Created, await created.Content.ReadAsStringAsync());
        return (await DataAsync(created)).GetProperty("id").GetGuid();
    }

    private async Task<Guid> WorkspaceLevelAsync()
    {
        using var scope = Fixture.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<GroundUpDbContext>();
        return await db.Set<ScopeLevel>().Where(l => l.Key == "workspace").Select(l => l.Id).SingleAsync();
    }
}
