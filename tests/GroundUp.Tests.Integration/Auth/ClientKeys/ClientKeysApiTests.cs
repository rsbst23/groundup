using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using FluentAssertions;
using GroundUp.Auth.Api.HealthChecks;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Tests.Common.Fixtures;
using GroundUp.Core.Scopes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GroundUp.Tests.Integration.Auth.ClientKeys;

/// <summary>
/// GU-143 task 8 through the HTTP pipeline: <c>/api/system/client-keys</c> (list, Rotate now with and without
/// <c>immediately</c>, import) for System Admins only, never with private material in a response or a log line; the
/// import refusals and the duplicate check; and the health check's states, read from the keys table.
/// </summary>
[Collection("ClientKeysApi")]
public sealed class ClientKeysApiTests : AuthFlowTestBase, IAsyncLifetime
{
    private const string BasePath = "/api/system/client-keys";

    private readonly ClientKeysApiFixture _fixture;

    public ClientKeysApiTests(ClientKeysApiFixture fixture) : base(fixture)
    {
        _fixture = fixture;
    }

    /// <summary>Each test starts with no keys and every client reachable and empty.</summary>
    public async Task InitializeAsync()
    {
        await using var context = Fixture.CreateAuthDbContext();
        await context.ClientKeys.ExecuteDeleteAsync();
        foreach (var target in FakeClientKeyPublisher.SharedTargets)
        {
            _fixture.Publisher.SetFailing(target, false);
            _fixture.Publisher.SetKidsByHand(target);
        }

        _fixture.Publisher.IsConfigured = true;
    }

    public Task DisposeAsync() => Task.CompletedTask;

    // ── Who may call ─────────────────────────────────────────────

    [Fact]
    public async Task Get_NoSession_Unauthorized()
    {
        (await Client.GetAsync(BasePath)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [InlineData("GET", "")]
    [InlineData("POST", "/rotate")]
    [InlineData("POST", "/import")]
    public async Task Every_NotASystemAdmin_ForbiddenWithSystemAdminRequired(string method, string path)
    {
        var userId = await SeedUserAsync($"kc-keys-{Guid.NewGuid():N}", $"keys-{Guid.NewGuid():N}@example.com");
        var request = CreateBearerRequest(new HttpMethod(method), BasePath + path, Fixture.GenerateTestToken(userId));
        if (method == "POST")
        {
            request.Content = JsonContent.Create(new { privateKeyPem = NewEcPem(), immediately = false });
        }

        var response = await Client.SendAsync(request);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.SystemAdminRequired);
        (await KeysAsync()).Should().BeEmpty("nothing was created");
    }

    // ── Rotate now ───────────────────────────────────────────────

    [Fact]
    public async Task Rotate_NoKeyYet_CreatesAndPublishesTheFirstKey()
    {
        var response = await SendAsAdminAsync(HttpMethod.Post, "/rotate", new { immediately = false });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var active = (await KeysAsync()).Should().ContainSingle().Which;
        active.Status.Should().Be(ClientKeyStatus.Active);
        FakeClientKeyPublisher.SharedTargets.Should().AllSatisfy(t => _fixture.Publisher.KidsOf(t).Should().BeEquivalentTo([active.Kid]));
    }

    [Fact]
    public async Task Rotate_ReplacesTheActiveKey_AndKeepsTheOldOnePublishedWhileItRetires()
    {
        var old = await FirstKeyAsync();

        var response = await SendAsAdminAsync(HttpMethod.Post, "/rotate", new { immediately = false });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var keys = await KeysAsync();
        var fresh = keys.Should().ContainSingle(k => k.Status == ClientKeyStatus.Active).Which;
        fresh.Kid.Should().NotBe(old.Kid);
        keys.Single(k => k.Id == old.Id).Status.Should().Be(ClientKeyStatus.Retiring);
        FakeClientKeyPublisher.SharedTargets.Should().AllSatisfy(t => _fixture.Publisher.KidsOf(t).Should().BeEquivalentTo([old.Kid, fresh.Kid]));

        var overview = Data(await response.Content.ReadFromJsonAsync<JsonElement>());
        overview.GetProperty("rotationInProgress").GetBoolean().Should().BeFalse();
        overview.GetProperty("keys").EnumerateArray().Select(k => k.GetProperty("kid").GetString()).Should().Contain([old.Kid, fresh.Kid]);
    }

    [Fact]
    public async Task Rotate_Immediately_RemovesTheOldKeyFromEveryClientAndRetiresIt()
    {
        var old = await FirstKeyAsync();

        var response = await SendAsAdminAsync(HttpMethod.Post, "/rotate", new { immediately = true });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var keys = await KeysAsync();
        var fresh = keys.Single(k => k.Status == ClientKeyStatus.Active);
        var retired = keys.Single(k => k.Id == old.Id);
        retired.Status.Should().Be(ClientKeyStatus.Retired);
        retired.ProviderReference.Should().BeNull("the private key is erased");
        FakeClientKeyPublisher.SharedTargets.Should().AllSatisfy(t => _fixture.Publisher.KidsOf(t).Should().BeEquivalentTo([fresh.Kid]));
    }

    [Fact]
    public async Task Rotate_AClientUnreachable_LeavesTheNewKeyPending_AndASecondRotateIsAConflict()
    {
        var old = await FirstKeyAsync();
        _fixture.Publisher.SetFailing(FakeClientKeyPublisher.SharedTargets[1], true);

        var first = await SendAsAdminAsync(HttpMethod.Post, "/rotate", new { immediately = false });

        first.StatusCode.Should().Be(HttpStatusCode.OK, "the background run finishes it");
        Data(await first.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("rotationInProgress").GetBoolean().Should().BeTrue();
        (await KeysAsync()).Single(k => k.Status == ClientKeyStatus.Active).Id.Should().Be(old.Id, "not activated before every client has it");

        var second = await SendAsAdminAsync(HttpMethod.Post, "/rotate", new { immediately = false });
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var import = await SendAsAdminAsync(HttpMethod.Post, "/import", new { privateKeyPem = NewEcPem() });
        import.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Rotate_IdentityProviderNotSetUp_Conflict()
    {
        _fixture.Publisher.IsConfigured = false;

        var response = await SendAsAdminAsync(HttpMethod.Post, "/rotate", new { immediately = false });

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await KeysAsync()).Should().BeEmpty();
    }

    // ── Import ───────────────────────────────────────────────────

    [Theory]
    [InlineData(ClientKeyAlgorithms.ES256)]
    [InlineData(ClientKeyAlgorithms.PS256)]
    public async Task Import_ValidKey_BecomesTheActiveImportedKey_WithNoPrivateMaterialInTheResponseOrTheLogs(string algorithm)
    {
        var old = await FirstKeyAsync();
        var pem = algorithm == ClientKeyAlgorithms.ES256 ? NewEcPem() : NewRsaPem(3072);
        var logLines = _fixture.Logs.All.Count;

        var response = await SendAsAdminAsync(HttpMethod.Post, "/import", new { privateKeyPem = pem });

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        var imported = (await KeysAsync()).Single(k => k.Status == ClientKeyStatus.Active);
        imported.Id.Should().NotBe(old.Id);
        imported.Origin.Should().Be(ClientKeyOrigin.Imported);
        imported.Algorithm.Should().Be(algorithm);
        FakeClientKeyPublisher.SharedTargets.Should().AllSatisfy(t => _fixture.Publisher.KidsOf(t).Should().Contain(imported.Kid));

        var body = await response.Content.ReadAsStringAsync();
        AssertNoPrivateMaterial(body, pem, imported.ProviderReference!);
        var key = Data(JsonDocument.Parse(body).RootElement).GetProperty("keys").EnumerateArray().Single(k => k.GetProperty("kid").GetString() == imported.Kid);
        key.GetProperty("publicJwk").GetProperty("alg").GetString().Should().Be(algorithm);
        key.GetProperty("needsReplacement").GetBoolean().Should().BeFalse("a new key is far from its date");

        var logged = string.Join("\n", _fixture.Logs.All.Skip(logLines).Select(l =>
            $"{l.Message} {l.Exception} {string.Join(" ", l.Properties.Select(p => $"{p.Key}={p.Value}"))}"));
        AssertNoPrivateMaterial(logged, pem, imported.ProviderReference!);
        logged.Should().Contain(imported.Kid, "the import is logged by kid");
    }

    [Fact]
    public async Task Import_TheSameKeyTwice_SecondIsRefusedAsAlreadyInUse()
    {
        await FirstKeyAsync();
        var pem = NewEcPem();
        (await SendAsAdminAsync(HttpMethod.Post, "/import", new { privateKeyPem = pem })).StatusCode.Should().Be(HttpStatusCode.OK);

        var again = await SendAsAdminAsync(HttpMethod.Post, "/import", new { privateKeyPem = pem });

        again.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorCodeAsync(again)).Should().Be(AuthErrorCodes.ClientKeyInvalid);
        (await again.Content.ReadAsStringAsync()).Should().Contain("already in use");
    }

    public static TheoryData<string, string> RefusedKeys()
    {
        using var ec = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        using var p384 = ECDsa.Create(ECCurve.NamedCurves.nistP384);
        using var rsa2048 = RSA.Create(2048);
        return new TheoryData<string, string>
        {
            { "", "Paste a private key" },
            { "not a key", "not a PEM block" },
            { ec.ExportECPrivateKeyPem(), "older EC PRIVATE KEY format" },
            { ec.ExportEncryptedPkcs8PrivateKeyPem("pw", new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000)), "encrypted" },
            { p384.ExportPkcs8PrivateKeyPem(), "not on P-256" },
            { rsa2048.ExportPkcs8PrivateKeyPem(), "2048 bits" },
            { ec.ExportSubjectPublicKeyInfoPem(), "not a private key" }
        };
    }

    [Theory]
    [MemberData(nameof(RefusedKeys))]
    public async Task Import_NotAnAcceptableKey_RefusedWithTheReason_AndNothingStored(string pem, string reason)
    {
        await FirstKeyAsync();

        var response = await SendAsAdminAsync(HttpMethod.Post, "/import", new { privateKeyPem = pem });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ErrorCodeAsync(response)).Should().Be(AuthErrorCodes.ClientKeyInvalid);
        (await response.Content.ReadAsStringAsync()).Should().Contain(reason);
        (await KeysAsync()).Should().ContainSingle("only the first key");
    }

    // ── List ─────────────────────────────────────────────────────

    [Fact]
    public async Task Get_SystemAdmin_ListsEveryKey_WithTheirPublicKeysOnly()
    {
        var old = await FirstKeyAsync();
        await SendAsAdminAsync(HttpMethod.Post, "/rotate", new { immediately = true });

        var response = await SendAsAdminAsync(HttpMethod.Get, "", null);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadAsStringAsync();
        var keys = Data(JsonDocument.Parse(body).RootElement).GetProperty("keys").EnumerateArray().ToList();
        keys.Should().HaveCount(2, "Retired keys stay listed");
        keys.Select(k => k.GetProperty("kid").GetString()).Should().Contain(old.Kid);
        keys.Should().AllSatisfy(k => k.GetProperty("publicJwk").TryGetProperty("d", out _).Should().BeFalse());
        foreach (var stored in await KeysAsync())
        {
            if (stored.ProviderReference is not null)
            {
                body.Should().NotContain(stored.ProviderReference);
            }
        }

        body.Should().NotContain("providerReference");
    }

    // ── Health ───────────────────────────────────────────────────

    [Fact]
    public async Task Health_NoActiveKey_Unhealthy()
    {
        var entry = await HealthAsync();

        entry.Status.Should().Be(HealthStatus.Unhealthy);
        entry.Description.Should().Contain("client-keys/repair");
    }

    [Fact]
    public async Task Health_IdentityProviderNotSetUp_Healthy()
    {
        _fixture.Publisher.IsConfigured = false;

        (await HealthAsync()).Status.Should().Be(HealthStatus.Healthy);
    }

    [Fact]
    public async Task Health_ActiveKeyOnEveryClient_Healthy()
    {
        var active = await FirstKeyAsync();

        var entry = await HealthAsync();

        entry.Status.Should().Be(HealthStatus.Healthy, entry.Description);
        entry.Data["activeKid"].Should().Be(active.Kid);
    }

    [Fact]
    public async Task Health_ClientsBehindAtTheLastCheck_DegradedWithTheWayOut()
    {
        var active = await FirstKeyAsync();
        await UpdateKeyAsync(active.Id, k => { k.LastVerifiedAt = DateTime.UtcNow; k.TargetsBehind = 2; });

        var entry = await HealthAsync();

        entry.Status.Should().Be(HealthStatus.Degraded);
        entry.Description.Should().Contain("2 clients").And.Contain("client-keys/repair");
    }

    [Fact]
    public async Task Health_RotationStuckOnANewKey_Degraded()
    {
        await FirstKeyAsync();
        _fixture.Publisher.SetFailing(FakeClientKeyPublisher.SharedTargets[0], true);
        await SendAsAdminAsync(HttpMethod.Post, "/rotate", new { immediately = false });
        var fresh = (await KeysAsync()).Single(k => k.Status == ClientKeyStatus.New);
        (await HealthAsync()).Description.Should().Contain("1 client did not").And.NotContain(fresh.Kid, "a rotation in its first hour is not stuck");

        await UpdateKeyAsync(fresh.Id, k => k.CreatedAt = DateTime.UtcNow.AddHours(-2));

        var entry = await HealthAsync();
        entry.Status.Should().Be(HealthStatus.Degraded);
        entry.Description.Should().Contain($"waiting since").And.Contain(fresh.Kid);
    }

    [Fact]
    public async Task Health_ImportedKeyNearItsDate_Degraded_AndFlaggedInTheList()
    {
        await FirstKeyAsync();
        (await SendAsAdminAsync(HttpMethod.Post, "/import", new { privateKeyPem = NewEcPem() })).StatusCode.Should().Be(HttpStatusCode.OK);
        var imported = (await KeysAsync()).Single(k => k.Status == ClientKeyStatus.Active);
        await UpdateKeyAsync(imported.Id, k => k.RotationDueAt = DateTime.UtcNow.AddDays(3));

        var entry = await HealthAsync();

        entry.Status.Should().Be(HealthStatus.Degraded);
        entry.Description.Should().Contain(imported.Kid).And.Contain("import its replacement");
        var listed = Data(await (await SendAsAdminAsync(HttpMethod.Get, "", null)).Content.ReadFromJsonAsync<JsonElement>())
            .GetProperty("keys").EnumerateArray().Single(k => k.GetProperty("kid").GetString() == imported.Kid);
        listed.GetProperty("needsReplacement").GetBoolean().Should().BeTrue();
    }

    // ── Helpers ──────────────────────────────────────────────────

    /// <summary>The first key, created and published by Rotate now on an empty table.</summary>
    private async Task<ClientKey> FirstKeyAsync()
    {
        (await SendAsAdminAsync(HttpMethod.Post, "/rotate", new { immediately = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        return (await KeysAsync()).Single();
    }

    private async Task<HttpResponseMessage> SendAsAdminAsync(HttpMethod method, string path, object? body)
    {
        var request = CreateBearerRequest(method, BasePath + path, await SystemAdminTokenAsync());
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await Client.SendAsync(request);
    }

    private string? _adminToken;

    private async Task<string> SystemAdminTokenAsync()
    {
        if (_adminToken is not null)
        {
            return _adminToken;
        }

        var adminId = await SeedUserAsync($"kc-keys-admin-{Guid.NewGuid():N}", $"keys-admin-{Guid.NewGuid():N}@example.com");
        await using var context = Fixture.CreateAuthDbContext();
        var systemAdminId = await context.Roles.Where(r => r.IsBuiltIn && r.Name == AuthRoleNames.SystemAdmin).Select(r => r.Id).SingleAsync();
        context.Memberships.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Membership(adminId, ScopeIds.System));
        context.UserRoles.Add(GroundUp.Tests.Integration.Scopes.TestLevels.Assignment(adminId, systemAdminId, ScopeIds.System));
        await context.SaveChangesAsync();
        return _adminToken = Fixture.GenerateTestToken(adminId);
    }

    private async Task<List<ClientKey>> KeysAsync()
    {
        await using var context = Fixture.CreateAuthDbContext();
        return await context.ClientKeys.AsNoTracking().ToListAsync();
    }

    private async Task UpdateKeyAsync(Guid id, Action<ClientKey> change)
    {
        await using var context = Fixture.CreateAuthDbContext();
        var key = await context.ClientKeys.SingleAsync(k => k.Id == id);
        change(key);
        await context.SaveChangesAsync();
    }

    private async Task<HealthReportEntry> HealthAsync()
    {
        var report = await Fixture.Services.GetRequiredService<HealthCheckService>()
            .CheckHealthAsync(r => r.Name == ClientKeysHealthCheck.Name);
        return report.Entries[ClientKeysHealthCheck.Name];
    }

    private static JsonElement Data(JsonElement response) => response.GetProperty("data");

    private static async Task<string?> ErrorCodeAsync(HttpResponseMessage response)
        => (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errorCode").GetString();

    private static void AssertNoPrivateMaterial(string text, string pem, string providerReference)
    {
        text.Should().NotContain("PRIVATE KEY");
        foreach (var line in pem.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 20 && !l.StartsWith("-----", StringComparison.Ordinal)))
        {
            text.Should().NotContain(line, "no part of the PEM");
        }

        text.Should().NotContain(providerReference, "the stored (encrypted) key is not shown either");
        text.Should().NotContain("\"d\":");
    }

    private static string NewEcPem()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return key.ExportPkcs8PrivateKeyPem();
    }

    private static string NewRsaPem(int bits)
    {
        using var key = RSA.Create(bits);
        return key.ExportPkcs8PrivateKeyPem();
    }
}
