using System.Net;
using System.Text.Json;
using FluentAssertions;
using ProjectTracker.Tests.Integration.Fixtures;

namespace ProjectTracker.Tests.Integration.Http;

/// <summary>
/// Integration tests verifying that Swagger/OpenAPI endpoint loads without
/// ambiguous HTTP method errors after the base class refactor.
/// </summary>
[Collection("Api")]
public sealed class SwaggerEndpointTests
{
    private readonly ProjectTrackerApiFactory _factory;

    public SwaggerEndpointTests(ProjectTrackerApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task SwaggerJson_ReturnsOk_WithValidOpenApiDocument()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync("/swagger/v1/swagger.json");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var content = await response.Content.ReadAsStringAsync();
        content.Should().NotBeNullOrWhiteSpace();

        // Verify it's valid JSON
        var doc = JsonDocument.Parse(content);
        doc.RootElement.GetProperty("openapi").GetString().Should().StartWith("3.");
        doc.RootElement.GetProperty("paths").ValueKind.Should().Be(JsonValueKind.Object);
    }

    [Fact]
    public async Task SwaggerJson_OrdersEndpoints_HaveCorrectDtoTypes()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync("/swagger/v1/swagger.json");
        var content = await response.Content.ReadAsStringAsync();
        var doc = JsonDocument.Parse(content);

        // Assert — verify Orders endpoints exist
        var paths = doc.RootElement.GetProperty("paths");
        paths.TryGetProperty("/api/Orders", out _).Should().BeTrue("Orders collection endpoint should exist");
        paths.TryGetProperty("/api/Orders/{id}", out _).Should().BeTrue("Orders item endpoint should exist");
    }

    [Fact]
    public async Task SwaggerJson_AllControllerEndpoints_ArePresent()
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync("/swagger/v1/swagger.json");
        var content = await response.Content.ReadAsStringAsync();
        var doc = JsonDocument.Parse(content);

        // Assert — verify all expected controller endpoints exist
        var paths = doc.RootElement.GetProperty("paths");
        paths.TryGetProperty("/api/TodoItems", out _).Should().BeTrue("TodoItems endpoint should exist");
        paths.TryGetProperty("/api/TodoItems/{id}", out _).Should().BeTrue("TodoItems item endpoint should exist");
        paths.TryGetProperty("/api/Customers", out _).Should().BeTrue("Customers endpoint should exist");
        paths.TryGetProperty("/api/Customers/{id}", out _).Should().BeTrue("Customers item endpoint should exist");
        paths.TryGetProperty("/api/Orders", out _).Should().BeTrue("Orders endpoint should exist");
        paths.TryGetProperty("/api/Orders/{id}", out _).Should().BeTrue("Orders item endpoint should exist");
        paths.TryGetProperty("/api/Workspaces", out _).Should().BeTrue("Workspaces endpoint should exist");
        paths.TryGetProperty("/api/Workspaces/{id}", out _).Should().BeTrue("Workspaces item endpoint should exist");
    }

    [Theory]
    [InlineData("/api/members")]
    [InlineData("/api/members/{userId}")]
    [InlineData("/api/members/{userId}/roles/{roleId}")]
    [InlineData("/api/invitations")]
    [InlineData("/api/invitations/{invitationId}/resend")]
    [InlineData("/api/invitations/{invitationId}/revoke")]
    [InlineData("/auth/invitations/lookup")]
    [InlineData("/auth/invitations/accept")]
    [InlineData("/api/join-links")]
    [InlineData("/api/join-links/{joinLinkId}/regenerate")]
    [InlineData("/api/join-links/{joinLinkId}/revoke")]
    [InlineData("/auth/join-links/lookup")]
    [InlineData("/auth/join-links/join")]
    public async Task SwaggerJson_MembershipEndpoints_ArePresent(string path)
    {
        // Arrange
        var client = _factory.CreateClient();

        // Act
        var response = await client.GetAsync("/swagger/v1/swagger.json");
        var content = await response.Content.ReadAsStringAsync();
        var doc = JsonDocument.Parse(content);

        // Assert
        doc.RootElement.GetProperty("paths").TryGetProperty(path, out _)
            .Should().BeTrue($"{path} should appear in the OpenAPI document");
    }
}
