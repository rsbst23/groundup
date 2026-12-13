using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Core.Dtos.Settings;
using GroundUp.Core.Enums;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;

namespace GroundUp.Tests.Integration.Settings;

/// <summary>
/// Admin tests via HTTP endpoints (levels read-only; POST/PUT/DELETE on groups and definitions).
/// Uses <see cref="SettingsApiFactory"/> with Testcontainers Postgres.
/// </summary>
[Collection("SettingsApi")]
public sealed class SettingsAdminCrudTests : IAsyncLifetime
{
    private readonly SettingsApiFactory _factory;
    private HttpClient _client = null!;

    public SettingsAdminCrudTests(SettingsApiFactory factory)
    {
        _factory = factory;
    }

    public Task InitializeAsync()
    {
        _client = _factory.CreateClient();
        return Task.CompletedTask;
    }

    public Task DisposeAsync()
    {
        SettingsApiFactory.TestScopeChain.Clear();
        _client.Dispose();
        return Task.CompletedTask;
    }

    #region Levels (read-only)

    [Fact]
    public async Task GetAllLevels_ReturnsTheSyncedSystemAndTenantLevels()
    {
        // Arrange
        await _factory.SyncLevelsAsync();

        // Act
        var response = await _client.GetAsync("/api/settings/levels");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content
            .ReadFromJsonAsync<OperationResult<List<ScopeLevelDto>>>();
        result!.Success.Should().BeTrue();
        var system = result.Data!.Single(l => l.Key == "system");
        var tenant = result.Data!.Single(l => l.Key == "tenant");
        system.ParentLevelId.Should().BeNull();
        tenant.ParentLevelId.Should().Be(system.Id);
        tenant.InheritsRoles.Should().BeTrue();
        tenant.AllowsNesting.Should().BeTrue();
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task LevelWrites_AreNotOffered_Return405(string method)
    {
        // Levels are registered in code (GU-105 D13); only GET remains
        var path = method == "POST" ? "/api/settings/levels" : $"/api/settings/levels/{Guid.NewGuid()}";
        using var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = JsonContent.Create(new { name = "Level" })
        };

        var response = await _client.SendAsync(request);

        response.StatusCode.Should().BeOneOf(HttpStatusCode.MethodNotAllowed, HttpStatusCode.NotFound);
    }

    #endregion

    #region Group CRUD

    [Fact]
    public async Task CreateGroup_ReturnsCreatedGroup()
    {
        // Arrange
        var key = $"Group_{Guid.NewGuid():N}"[..20];
        var dto = new CreateSettingGroupDto(key, "My Group", "A test group", "icon-cog", 1);

        // Act
        var response = await _client.PostAsJsonAsync("/api/settings/groups", dto);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content.ReadFromJsonAsync<OperationResult<SettingGroupDto>>();
        result!.Success.Should().BeTrue();
        result.Data!.Key.Should().Be(key);
        result.Data.DisplayName.Should().Be("My Group");
        result.Data.Description.Should().Be("A test group");
        result.Data.Icon.Should().Be("icon-cog");
        result.Data.DisplayOrder.Should().Be(1);
        result.Data.Id.Should().NotBeEmpty();
    }

    [Fact]
    public async Task DeleteGroup_Succeeds()
    {
        // Arrange
        var key = $"Group_{Guid.NewGuid():N}"[..20];
        var createDto = new CreateSettingGroupDto(key, "Delete Me", null, null, 0);
        var createResponse = await _client.PostAsJsonAsync("/api/settings/groups", createDto);
        createResponse.EnsureSuccessStatusCode();
        var created = (await createResponse.Content
            .ReadFromJsonAsync<OperationResult<SettingGroupDto>>())!.Data!;

        // Act
        var response = await _client.DeleteAsync($"/api/settings/groups/{created.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    #endregion

    #region Definition CRUD

    [Fact]
    public async Task CreateDefinition_WithOptionsAndAllowedLevels_ReturnsFullDefinition()
    {
        // Arrange
        var level = await GetLevelAsync(ScopeLevelKeys.System);
        var key = $"Def_{Guid.NewGuid():N}"[..20];

        var options = new List<CreateSettingOptionDto>
        {
            new("light", "Light Theme", 0, true, null),
            new("dark", "Dark Theme", 1, false, null),
            new("auto", "Auto", 2, false, null)
        };

        var dto = new CreateSettingDefinitionDto(
            Key: key,
            DataType: SettingDataType.String,
            DefaultValue: "light",
            GroupId: null,
            DisplayName: "Theme Setting",
            Description: "Choose a theme",
            Placeholder: null,
            Category: "Appearance",
            DisplayOrder: 0,
            IsVisible: true,
            IsReadOnly: false,
            AllowMultiple: false,
            IsEncrypted: false,
            IsSecret: false,
            IsRequired: false,
            MinValue: null,
            MaxValue: null,
            MinLength: null,
            MaxLength: null,
            RegexPattern: null,
            ValidationMessage: null,
            DependsOnKey: null,
            DependsOnOperator: null,
            DependsOnValue: null,
            Options: options,
            AllowedLevelIds: new List<Guid> { level.Id });

        // Act
        var response = await _client.PostAsJsonAsync("/api/settings/definitions", dto);

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content
            .ReadFromJsonAsync<OperationResult<SettingDefinitionDto>>();
        result!.Success.Should().BeTrue();
        result.Data!.Key.Should().Be(key);
        result.Data.DataType.Should().Be(SettingDataType.String);
        result.Data.DefaultValue.Should().Be("light");
        result.Data.DisplayName.Should().Be("Theme Setting");
        result.Data.Category.Should().Be("Appearance");
        result.Data.Id.Should().NotBeEmpty();
        result.Data.AllowedLevelIds.Should().Equal(level.Id);
        result.Data.Options.Select(o => o.Value).Should().Equal("light", "dark", "auto");

        // GET by id returns the same allowed levels and options, under these JSON names
        var getResponse = await _client.GetAsync($"/api/settings/definitions/{result.Data.Id}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        using var json = System.Text.Json.JsonDocument.Parse(await getResponse.Content.ReadAsStringAsync());
        var data = json.RootElement.GetProperty("data");
        data.GetProperty("allowedLevelIds").EnumerateArray().Select(e => e.GetGuid())
            .Should().Equal(level.Id);
        data.GetProperty("options").EnumerateArray().Select(e => e.GetProperty("value").GetString())
            .Should().Equal("light", "dark", "auto");
        data.GetProperty("options")[0].GetProperty("isDefault").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task SetValue_ThenResolve_ReturnsSetValue()
    {
        // Arrange
        var level = await GetLevelAsync(ScopeLevelKeys.System);
        var key = $"Def_{Guid.NewGuid():N}"[..20];

        await CreateSimpleDefinitionAsync(key, SettingDataType.String, "default", level.Id);

        // Configure scope chain to include the system level
        SettingsApiFactory.TestScopeChain.Clear();
        SettingsApiFactory.TestScopeChain.Add(new SettingScopeEntry(level.Id, ScopeIds.System));

        // Act — set a value
        var setDto = new SetSettingValueDto("custom-value", level.Id, null);
        var setResponse = await _client.PutAsJsonAsync($"/api/settings/{key}", setDto);
        setResponse.EnsureSuccessStatusCode();

        // Act — resolve the value
        var getResponse = await _client.GetAsync($"/api/settings/{key}");
        getResponse.EnsureSuccessStatusCode();
        var resolved = await getResponse.Content.ReadFromJsonAsync<OperationResult<string>>();

        // Assert
        resolved!.Success.Should().BeTrue();
        resolved.Data.Should().Be("custom-value");
    }

    [Fact]
    public async Task SetValue_TenantLevelWithoutScope_Returns400()
    {
        // Arrange
        var tenant = await GetLevelAsync(ScopeLevelKeys.Tenant);
        var key = $"Def_{Guid.NewGuid():N}"[..20];
        await CreateSimpleDefinitionAsync(key, SettingDataType.String, "default", tenant.Id);

        // Act
        var response = await _client.PutAsJsonAsync($"/api/settings/{key}", new SetSettingValueDto("v", tenant.Id, null));

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var result = await response.Content.ReadFromJsonAsync<OperationResult<object>>();
        result!.Message.Should().Be("A scope is required at the 'tenant' level.");
    }

    [Fact]
    public async Task DeleteDefinition_RemovesDefinition()
    {
        // Arrange
        var level = await GetLevelAsync(ScopeLevelKeys.System);
        var key = $"Def_{Guid.NewGuid():N}"[..20];
        var definition = await CreateSimpleDefinitionAsync(key, SettingDataType.String, "x", level.Id);

        // Act
        var response = await _client.DeleteAsync($"/api/settings/definitions/{definition.Id}");

        // Assert
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        // Verify it's gone — resolving should return NotFound
        var getResponse = await _client.GetAsync($"/api/settings/{key}");
        getResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetAllDefinitions_ReturnsDefinitions()
    {
        // Arrange — create a definition to ensure at least one exists
        var level = await GetLevelAsync(ScopeLevelKeys.System);
        var key = $"Def_{Guid.NewGuid():N}"[..20];
        await CreateSimpleDefinitionAsync(key, SettingDataType.String, "val", level.Id);

        // Act
        var response = await _client.GetAsync($"/api/settings/definitions?searchTerm={key}");

        // Assert — a page (GU-91), searched by key, with the paging headers
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await response.Content
            .ReadFromJsonAsync<OperationResult<PaginatedData<SettingDefinitionDto>>>();
        result!.Success.Should().BeTrue();
        result.Data!.Items.Should().ContainSingle(d => d.Key == key);
        response.Headers.GetValues("X-Total-Count").Should().Equal("1");
    }

    #endregion

    #region Helper Methods

    private Task<ScopeLevelDto> GetLevelAsync(string key) => _factory.GetLevelAsync(key);

    private async Task<SettingDefinitionDto> CreateSimpleDefinitionAsync(
        string key, SettingDataType dataType, string? defaultValue, Guid allowedLevelId)
    {
        var dto = new CreateSettingDefinitionDto(
            Key: key,
            DataType: dataType,
            DefaultValue: defaultValue,
            GroupId: null,
            DisplayName: key,
            Description: null,
            Placeholder: null,
            Category: null,
            DisplayOrder: 0,
            IsVisible: true,
            IsReadOnly: false,
            AllowMultiple: false,
            IsEncrypted: false,
            IsSecret: false,
            IsRequired: false,
            MinValue: null,
            MaxValue: null,
            MinLength: null,
            MaxLength: null,
            RegexPattern: null,
            ValidationMessage: null,
            DependsOnKey: null,
            DependsOnOperator: null,
            DependsOnValue: null,
            Options: null,
            AllowedLevelIds: new List<Guid> { allowedLevelId });

        var response = await _client.PostAsJsonAsync("/api/settings/definitions", dto);
        response.EnsureSuccessStatusCode();
        var result = await response.Content.ReadFromJsonAsync<OperationResult<SettingDefinitionDto>>();
        result!.Success.Should().BeTrue();
        return result.Data!;
    }

    #endregion
}
