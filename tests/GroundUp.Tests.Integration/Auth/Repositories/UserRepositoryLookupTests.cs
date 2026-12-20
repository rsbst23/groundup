using FluentAssertions;

namespace GroundUp.Tests.Integration.Auth.Repositories;

/// <summary>
/// Integration tests verifying UserRepository lookup methods.
/// Property 4: UserRepository ExternalUserId lookup returns correct user.
/// Property 5: UserRepository email lookup is case-insensitive.
/// Validates: Requirements 9.2, 9.3, 9.4
/// </summary>
[Collection("AuthPostgres")]
public sealed class UserRepositoryLookupTests : AuthIntegrationTestBase
{
    public UserRepositoryLookupTests(AuthPostgresFixture fixture) : base(fixture) { }

    [Fact]
    public async Task GetByExternalUserIdAsync_ReturnsCorrectUser()
    {
        // Arrange
        var externalId = $"auth0|{Guid.NewGuid():N}";
        var userId = await SeedUserAsync(externalId, $"user-{Guid.NewGuid():N}@test.com", "Test User");
        var repo = CreateUserRepository();

        // Act
        var result = await repo.GetByExternalUserIdAsync(externalId, realmName: null);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Id.Should().Be(userId);
        result.Data!.ExternalUserId.Should().Be(externalId);
    }

    [Fact]
    public async Task GetByExternalUserIdAsync_WithNonExistentId_ReturnsNotFound()
    {
        // Arrange
        await SeedUserAsync($"auth0|{Guid.NewGuid():N}", $"user-{Guid.NewGuid():N}@test.com");
        var repo = CreateUserRepository();

        // Act
        var result = await repo.GetByExternalUserIdAsync("auth0|nonexistent", realmName: null);

        // Assert
        result.Success.Should().BeFalse();
        result.StatusCode.Should().Be(404);
    }

    [Fact]
    public async Task GetByExternalUserIdAsync_SameSubInTwoRealms_ReturnsEachRealmsUser()
    {
        // GU-69 part 2: a person is a realm and a sub
        var sub = Guid.NewGuid().ToString();
        var shared = await SeedUserAsync(sub, $"user-{Guid.NewGuid():N}@test.com");
        var enterprise = await SeedUserAsync(sub, $"user-{Guid.NewGuid():N}@test.com", realmName: "org-a");
        var repo = CreateUserRepository();

        (await repo.GetByExternalUserIdAsync(sub, realmName: null)).Data!.Id.Should().Be(shared);
        (await repo.GetByExternalUserIdAsync(sub, "org-a")).Data!.Id.Should().Be(enterprise);
        (await repo.GetByExternalUserIdAsync(sub, "org-b")).StatusCode.Should().Be(404);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("org-a")]
    public async Task SaveChanges_SameSubTwiceInOneRealm_IsRefusedByTheIndex(string? realmName)
    {
        // Nulls not distinct: the shared realm (null) counts as one realm
        var sub = Guid.NewGuid().ToString();
        await SeedUserAsync(sub, $"user-{Guid.NewGuid():N}@test.com", realmName: realmName);

        var second = () => SeedUserAsync(sub, $"user-{Guid.NewGuid():N}@test.com", realmName: realmName);

        await second.Should().ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>();
    }

    [Fact]
    public async Task SaveChanges_TwoPendingUsersOfOneRealm_AreAllowed()
    {
        // Pending users have no sub yet; the filter keeps them out of the index
        DbContext.Users.Add(new GroundUp.Auth.Core.Entities.User { Email = $"p-{Guid.NewGuid():N}@test.com", DisplayName = "P", RealmName = "org-a" });
        DbContext.Users.Add(new GroundUp.Auth.Core.Entities.User { Email = $"p-{Guid.NewGuid():N}@test.com", DisplayName = "P", RealmName = "org-a" });

        var save = () => DbContext.SaveChangesAsync();

        await save.Should().NotThrowAsync();
    }
    [Fact]
    public async Task GetByEmailAsync_ExactCase_ReturnsUser()
    {
        // Arrange
        var email = $"User-{Guid.NewGuid():N}@Example.com";
        var userId = await SeedUserAsync($"auth0|{Guid.NewGuid():N}", email, "Test User");
        var repo = CreateUserRepository();

        // Act
        var result = await repo.GetByEmailAsync(email, realmName: null);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Id.Should().Be(userId);
    }

    [Fact]
    public async Task GetByEmailAsync_DifferentCase_ReturnsSameUser()
    {
        // Arrange
        var email = $"TestUser-{Guid.NewGuid():N}@Example.COM";
        var userId = await SeedUserAsync($"auth0|{Guid.NewGuid():N}", email, "Test User");
        var repo = CreateUserRepository();

        // Act — query with all lowercase
        var result = await repo.GetByEmailAsync(email.ToLower(), realmName: null);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Id.Should().Be(userId);
    }

    [Fact]
    public async Task GetByEmailAsync_UpperCase_ReturnsSameUser()
    {
        // Arrange
        var email = $"mixedcase-{Guid.NewGuid():N}@test.com";
        var userId = await SeedUserAsync($"auth0|{Guid.NewGuid():N}", email, "Test User");
        var repo = CreateUserRepository();

        // Act — query with all uppercase
        var result = await repo.GetByEmailAsync(email.ToUpper(), realmName: null);

        // Assert
        result.Success.Should().BeTrue();
        result.Data!.Id.Should().Be(userId);
    }

    [Fact]
    public async Task GetByEmailAsync_WithNonExistentEmail_ReturnsNotFound()
    {
        // Arrange
        await SeedUserAsync($"auth0|{Guid.NewGuid():N}", $"user-{Guid.NewGuid():N}@test.com");
        var repo = CreateUserRepository();

        // Act
        var result = await repo.GetByEmailAsync("nonexistent@nowhere.com", realmName: null);

        // Assert
        result.Success.Should().BeFalse();
        result.StatusCode.Should().Be(404);
    }
}

