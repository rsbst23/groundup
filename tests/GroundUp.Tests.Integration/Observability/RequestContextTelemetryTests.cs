using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GroundUp.Api.Middleware;
using GroundUp.Auth.Api.Middleware;
using GroundUp.Auth.Core;
using GroundUp.Core.Diagnostics;
using GroundUp.Data.Postgres;
using GroundUp.Tests.Common.Diagnostics;
using GroundUp.Tests.Integration.Auth;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GroundUp.Tests.Integration.Observability;

/// <summary>
/// GU-123 on a real host: every log line and span of a request carries its correlation ID and, once authenticated, the
/// user, tenant and scope it ran in. Two requests in two scopes (two tabs) never mix; refusals carry the context too;
/// events show as spans under the request; a background run has a correlation ID of its own. The host is shared with
/// other test classes, so each test finds its own lines and spans by the correlation ID it sent.
/// </summary>
[Collection("AuthFlow")]
public sealed class RequestContextTelemetryTests : AdminApiTestBase
{
    private const string PermissionLine = "PolicyPermission created";

    public RequestContextTelemetryTests(AuthFlowTestFixture fixture) : base(fixture)
    {
    }

    private Task<HttpResponseMessage> SendAsync(HttpMethod method, string url, string? token, string correlationId, string? scope = null, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (token is not null)
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
        request.Headers.Add(CorrelationIdMiddleware.HeaderName, correlationId);
        if (scope is not null)
            request.Headers.Add(RequestScopeResolutionMiddleware.HeaderName, scope);
        if (body is not null)
            request.Content = JsonContent.Create(body);
        return Client.SendAsync(request);
    }

    /// <summary>Creates a policy with one permission: its handler logs a line inside the request.</summary>
    private async Task<string> CreatePolicyAsync(Organization org, string token, string? scope)
    {
        await EnsurePermissionAsync(PermissionKeysAuth.MembersRead);
        var correlationId = $"policy-{Guid.NewGuid():N}";
        var response = await SendAsync(HttpMethod.Post, "/api/policies", token, correlationId, scope,
            new { name = $"Telemetry {Guid.NewGuid():N}", permissionKeys = new[] { PermissionKeysAuth.MembersRead } });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return correlationId;
    }

    private CapturedLog HandlerLine(string correlationId)
        => Fixture.Logs.ForCorrelation(correlationId).Should().ContainSingle(l => l.Message.StartsWith(PermissionLine)).Subject;

    /// <summary>The spans of a request; its own span is written just after the response, so wait for it briefly.</summary>
    private static async Task<IReadOnlyList<Activity>> SpansAsync(ActivityCapture capture, string correlationId)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var spans = capture.ForCorrelation(correlationId);
            if (spans.Count > 0)
                return spans;
            await Task.Delay(50);
        }

        return [];
    }

    [Fact]
    public async Task ARequest_ItsLinesCarryItsCorrelationId_User_Tenant_AndTheTokensDefaultScope()
    {
        var org = await SeedOrganizationAsync();

        var correlationId = await CreatePolicyAsync(org, org.AdminToken, scope: null);

        var line = HandlerLine(correlationId);
        line["UserId"].Should().Be(org.AdminId.ToString());
        line["TenantId"].Should().Be(org.TenantId.ToString());
        line["ScopeKey"].Should().Be($"tenant:{org.TenantId}");
    }

    [Fact]
    public async Task TwoRequestsInTwoScopes_LogTheirOwnTenantAndScope()
    {
        var first = await SeedOrganizationAsync();
        var second = await SeedOrganizationAsync();
        await SeedMembershipAsync(first.AdminId, second.TenantId);
        await AssignRoleToUserAsync(first.AdminId, second.AdminRoleId, second.TenantId);

        var inFirst = await CreatePolicyAsync(first, first.AdminToken, $"tenant:{first.TenantId}");
        var inSecond = await CreatePolicyAsync(first, first.AdminToken, $"tenant:{second.TenantId}");

        HandlerLine(inFirst)["ScopeKey"].Should().Be($"tenant:{first.TenantId}");
        HandlerLine(inFirst)["TenantId"].Should().Be(first.TenantId.ToString());
        HandlerLine(inSecond)["ScopeKey"].Should().Be($"tenant:{second.TenantId}");
        HandlerLine(inSecond)["TenantId"].Should().Be(second.TenantId.ToString());
        HandlerLine(inSecond)["UserId"].Should().Be(first.AdminId.ToString());
    }

    [Fact]
    public async Task ARefusedScope_ItsRefusalLineCarriesTheUserAndTheTokensScope()
    {
        var org = await SeedOrganizationAsync();
        var other = await SeedOrganizationAsync();
        var correlationId = $"refused-{Guid.NewGuid():N}";

        var response = await SendAsync(HttpMethod.Get, "/api/members", org.AdminToken, correlationId, $"tenant:{other.TenantId}");

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var line = Fixture.Logs.ForCorrelation(correlationId).Should().ContainSingle(l => l.Message.StartsWith("Request scope")).Subject;
        line["UserId"].Should().Be(org.AdminId.ToString());
        line["ScopeKey"].Should().Be($"tenant:{org.TenantId}", "the refused scope is not the one the request ran in");
    }

    [Fact]
    public async Task ARequest_ItsSpanCarriesTheContext_WithTheEventsSpansUnderIt()
    {
        using var capture = new ActivityCapture("Microsoft.AspNetCore", GroundUpTelemetry.EventsSourceName);
        var org = await SeedOrganizationAsync();

        var correlationId = await CreatePolicyAsync(org, org.AdminToken, scope: null);

        var spans = await SpansAsync(capture, correlationId);
        var request = spans.Should().ContainSingle(s => s.GetTagItem(GroundUpTelemetry.Tags.CorrelationId) as string == correlationId).Subject;
        request.GetTagItem(GroundUpTelemetry.Tags.UserId).Should().Be(org.AdminId.ToString());
        request.GetTagItem(GroundUpTelemetry.Tags.TenantId).Should().Be(org.TenantId.ToString());
        request.GetTagItem(GroundUpTelemetry.Tags.ScopeKey).Should().Be($"tenant:{org.TenantId}");
        var publish = spans.Should().ContainSingle(s => s.DisplayName == "publish EntityCreatedEvent<PolicyPermissionDto>").Subject;
        publish.ParentSpanId.Should().Be(request.SpanId);
        spans.Should().Contain(s => s.DisplayName == "handle EntityCreatedEvent<PolicyPermissionDto>" && s.ParentSpanId == publish.SpanId);
    }

    [Fact]
    public async Task ASignedOutRequest_ItsSpanHasItsCorrelationId_AndNoUser()
    {
        using var capture = new ActivityCapture("Microsoft.AspNetCore");
        var correlationId = $"signed-out-{Guid.NewGuid():N}";

        await SendAsync(HttpMethod.Get, "/auth/me", token: null, correlationId);

        var request = (await SpansAsync(capture, correlationId)).Should().ContainSingle().Subject;
        request.GetTagItem(GroundUpTelemetry.Tags.UserId).Should().BeNull();
        request.GetTagItem(GroundUpTelemetry.Tags.TenantId).Should().BeNull();
    }

    [Fact]
    public async Task AnInvitation_LeavesTheInviteesEmailInNoLogLine()
    {
        var org = await SeedOrganizationAsync();
        var email = $"telemetry-invite-{org.Suffix}@example.com";
        var correlationId = $"invite-{Guid.NewGuid():N}";

        var response = await SendAsync(HttpMethod.Post, "/api/invitations", org.AdminToken, correlationId, body: new { email, roleId = org.AdminRoleId });

        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        Fixture.Logs.All.Should().NotContain(l => Mentions(l, email));
    }

    [Fact]
    public async Task ASignIn_LeavesTheUsersEmailInNoLogLine()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email = $"telemetry-signin-{suffix}@example.com";
        var tenantId = await SeedTenantAsync("Telemetry Corp", $"telemetry-{suffix}");
        var sub = $"kc-telemetry-{suffix}";
        var userId = await SeedUserAsync(sub, email);
        await SeedMembershipAsync(userId, tenantId);
        var state = await CreatePendingFlowStateAsync(GroundUp.Auth.Core.Enums.FlowType.Login, returnUrl: "/session");
        SetupFullSuccessfulCallback(sub, state.Nonce, email);

        var response = await Client.SendAsync(CreateCallbackRequest("auth-code-telemetry", state.StateToken));

        response.StatusCode.Should().Be(HttpStatusCode.Redirect, "the sign-in completed");
        Fixture.Logs.All.Should().NotContain(l => Mentions(l, email));
    }

    private static bool Mentions(CapturedLog line, string text)
        => line.Message.Contains(text, StringComparison.OrdinalIgnoreCase)
            || line.Properties.Values.Any(v => v?.ToString()?.Contains(text, StringComparison.OrdinalIgnoreCase) == true)
            || line.Exception?.ToString().Contains(text, StringComparison.OrdinalIgnoreCase) == true;

    [Fact]
    public async Task TheSeeding_IsABackgroundRun_WithACorrelationIdOfItsOwn()
    {
        var logger = Fixture.Services.GetRequiredService<ILogger<DataSeederRunner>>();
        var before = Fixture.Logs.All.Count;

        await new DataSeederRunner(Fixture.Services, logger).StartAsync(CancellationToken.None);

        var lines = Fixture.Logs.All.Skip(before).Where(l => l["BackgroundRun"] == "Data seeding").ToList();
        lines.Should().NotBeEmpty();
        var ids = lines.Select(l => l["CorrelationId"]).Distinct().ToList();
        ids.Should().ContainSingle();
        Guid.TryParse(ids[0], out _).Should().BeTrue();
        lines.Should().OnlyContain(l => l["UserId"] == null, "a background run belongs to no request");
    }
}
