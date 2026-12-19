using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Repositories;
using GroundUp.Core;
using GroundUp.Data.Postgres;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Tests.Integration.Auth.Repositories;

/// <summary>
/// GU-143 design §3 against real Postgres: the filtered unique indexes allow at most one New and one Active key per
/// purpose and one key in use by thumbprint, which is what lets several API instances rotate without a lock.
/// </summary>
[Collection("AuthPostgres")]
public sealed class ClientKeyRepositoryTests : AuthIntegrationTestBase, IAsyncLifetime
{
    public ClientKeyRepositoryTests(AuthPostgresFixture fixture) : base(fixture) { }

    // Only these tests use the table; each starts from it empty
    public Task InitializeAsync() => DbContext.ClientKeys.ExecuteDeleteAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private ClientKeyRepository CreateRepository() => new(Fixture.CreateContext(), new PostgresUniqueConstraintDetector());

    [Fact]
    public async Task AddAsync_SavesTheKey_WithItsAuditTime()
    {
        var before = DateTime.UtcNow.AddSeconds(-1);

        var result = await CreateRepository().AddAsync(Key(ClientKeyStatus.Active));

        result.StatusCode.Should().Be(201);
        result.Data!.Id.Should().NotBeEmpty();
        result.Data.CreatedAt.Should().BeOnOrAfter(before);
        var saved = await CreateRepository().GetActiveAsync(ClientKeyPurpose.KeycloakClients);
        saved.Should().BeEquivalentTo(result.Data, o => o.Using<DateTime>(c => c.Subject.Should().BeCloseTo(c.Expectation, TimeSpan.FromMilliseconds(1))).WhenTypeIs<DateTime>());
    }

    [Theory]
    [InlineData(ClientKeyStatus.Active)]
    [InlineData(ClientKeyStatus.New)]
    public async Task AddAsync_ASecondKeyWithThatStatusForThePurpose_409(ClientKeyStatus status)
    {
        (await CreateRepository().AddAsync(Key(status))).Success.Should().BeTrue();

        var second = await CreateRepository().AddAsync(Key(status));

        second.StatusCode.Should().Be(409);
        second.ErrorCode.Should().Be(ErrorCodes.Conflict);
    }

    [Fact]
    public async Task AddAsync_OneActiveAndOneNewPerPurpose_AndEachPurposeItsOwn()
    {
        var repository = CreateRepository();

        (await repository.AddAsync(Key(ClientKeyStatus.Active))).Success.Should().BeTrue();
        (await CreateRepository().AddAsync(Key(ClientKeyStatus.New))).Success.Should().BeTrue();
        (await CreateRepository().AddAsync(Key(ClientKeyStatus.Active, ClientKeyPurpose.Provisioning))).Success.Should().BeTrue();
        (await CreateRepository().AddAsync(Key(ClientKeyStatus.Retiring))).Success.Should().BeTrue();
        (await CreateRepository().AddAsync(Key(ClientKeyStatus.Retiring))).Success.Should().BeTrue("Retiring keys are not limited");
    }

    [Fact]
    public async Task AddAsync_TheSameKeyTwice_409_UnlessTheFirstIsRetired()
    {
        var thumbprint = Guid.NewGuid().ToString("N");
        (await CreateRepository().AddAsync(Key(ClientKeyStatus.Retiring, thumbprint: thumbprint))).Success.Should().BeTrue();

        (await CreateRepository().AddAsync(Key(ClientKeyStatus.New, thumbprint: thumbprint))).StatusCode.Should().Be(409);

        await DbContext.ClientKeys.Where(k => k.Thumbprint == thumbprint)
            .ExecuteUpdateAsync(s => s.SetProperty(k => k.Status, ClientKeyStatus.Retired));
        (await CreateRepository().AddAsync(Key(ClientKeyStatus.New, thumbprint: thumbprint))).Success.Should().BeTrue();
    }

    [Fact]
    public async Task GetAndList_FindKeysByStatus_PublishedOldestFirstWithoutRetired()
    {
        var retired = (await CreateRepository().AddAsync(Key(ClientKeyStatus.Retired))).Data!;
        var retiring = (await CreateRepository().AddAsync(Key(ClientKeyStatus.Retiring))).Data!;
        var active = (await CreateRepository().AddAsync(Key(ClientKeyStatus.Active))).Data!;
        var fresh = (await CreateRepository().AddAsync(Key(ClientKeyStatus.New))).Data!;
        var other = (await CreateRepository().AddAsync(Key(ClientKeyStatus.Active, ClientKeyPurpose.Provisioning))).Data!;
        var repository = CreateRepository();

        (await repository.GetActiveAsync(ClientKeyPurpose.KeycloakClients))!.Kid.Should().Be(active.Kid);
        (await repository.GetNewAsync(ClientKeyPurpose.KeycloakClients))!.Kid.Should().Be(fresh.Kid);
        (await repository.GetNewAsync(ClientKeyPurpose.Provisioning)).Should().BeNull();
        (await repository.ListPublishedAsync(ClientKeyPurpose.KeycloakClients)).Select(k => k.Kid)
            .Should().Equal(retiring.Kid, active.Kid, fresh.Kid);
        (await repository.ListAsync()).Select(k => k.Kid)
            .Should().Equal(other.Kid, fresh.Kid, active.Kid, retiring.Kid, retired.Kid);
    }

    [Fact]
    public async Task AddAsync_RetiredKey_KeepsNoKeyMaterial()
    {
        var saved = (await CreateRepository().AddAsync(Key(ClientKeyStatus.Retired) with { ProviderReference = null })).Data!;

        var row = await Fixture.CreateContext().ClientKeys.AsNoTracking().SingleAsync(k => k.Id == saved.Id);
        row.ProviderReference.Should().BeNull();
    }

    private static StoredClientKeyDto Key(
        ClientKeyStatus status, ClientKeyPurpose purpose = ClientKeyPurpose.KeycloakClients, string? thumbprint = null) => new()
    {
        Kid = Guid.NewGuid().ToString("N"),
        Purpose = purpose,
        Provider = "database",
        ProviderReference = "encrypted",
        Algorithm = ClientKeyAlgorithms.ES256,
        PublicJwk = "{}",
        Thumbprint = thumbprint ?? Guid.NewGuid().ToString("N"),
        Status = status,
        Origin = ClientKeyOrigin.Generated,
        RotationDueAt = DateTime.UtcNow.AddDays(90)
    };
}
