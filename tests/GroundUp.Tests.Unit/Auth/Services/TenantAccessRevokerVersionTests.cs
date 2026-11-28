using GroundUp.Auth.Core.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Membership;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace GroundUp.Tests.Unit.Auth.Services;

/// <summary>
/// GU-103: ending a user's access also bumps their cache version, so hierarchy entries of the
/// tenants below go stale too.
/// </summary>
public sealed class TenantAccessRevokerVersionTests
{
    [Fact]
    public void EvictPermissions_RemovesTheEntryAndBumpsTheUser()
    {
        var cache = new MemoryCache(new MemoryCacheOptions());
        var versions = new PermissionCacheVersions();
        var sut = new TenantAccessRevoker(
            Substitute.For<ITokenRevocationStore>(), cache, NullLogger<TenantAccessRevoker>.Instance, versions: versions);
        var userId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        cache.Set(PermissionCacheKeys.For(userId, tenantId), "entry");

        sut.EvictPermissions(userId, tenantId);

        Assert.False(cache.TryGetValue(PermissionCacheKeys.For(userId, tenantId), out _));
        Assert.Equal(1, versions.CurrentUser(userId));
    }

    [Fact]
    public async Task EndAccessAsync_BumpsTheUser()
    {
        var versions = new PermissionCacheVersions();
        var sut = new TenantAccessRevoker(
            Substitute.For<ITokenRevocationStore>(), new MemoryCache(new MemoryCacheOptions()),
            NullLogger<TenantAccessRevoker>.Instance, versions: versions);
        var userId = Guid.NewGuid();

        await sut.EndAccessAsync(userId, Guid.NewGuid());

        Assert.Equal(1, versions.CurrentUser(userId));
    }
}
