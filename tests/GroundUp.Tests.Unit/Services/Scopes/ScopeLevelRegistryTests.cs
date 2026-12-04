using FluentAssertions;
using GroundUp.Core.Dtos.Scopes;
using GroundUp.Data.Abstractions;
using GroundUp.Services.Scopes;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace GroundUp.Tests.Unit.Services.Scopes;

/// <summary>
/// Tests for <see cref="ScopeLevelRegistry"/>: lazy load, caching, lookups and invalidation.
/// </summary>
public sealed class ScopeLevelRegistryTests
{
    private static readonly ScopeLevelDto System = new(Guid.NewGuid(), "system", "System", null, null, false, false, 0);
    private static readonly ScopeLevelDto Tenant = new(Guid.NewGuid(), "tenant", "Tenant", null, System.Id, true, true, 1);

    private readonly IScopeLevelRepository _repository = Substitute.For<IScopeLevelRepository>();
    private readonly ScopeLevelRegistry _sut;

    public ScopeLevelRegistryTests()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => _repository);
        _sut = new ScopeLevelRegistry(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    [Fact]
    public async Task GetAllAsync_CalledTwice_ReadsTheTableOnce()
    {
        _repository.GetAllAsync(Arg.Any<CancellationToken>()).Returns(new List<ScopeLevelDto> { System, Tenant });

        var first = await _sut.GetAllAsync();
        var second = await _sut.GetAllAsync();

        first.Should().Equal(System, Tenant);
        second.Should().BeSameAs(first);
        await _repository.Received(1).GetAllAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task GetAllAsync_EmptyTable_IsNotCached()
    {
        _repository.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<ScopeLevelDto>(), new List<ScopeLevelDto> { System });

        (await _sut.GetAllAsync()).Should().BeEmpty();
        (await _sut.GetAllAsync()).Should().Equal(System);

        await _repository.Received(2).GetAllAsync(Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("tenant")]
    [InlineData("TENANT")]
    public async Task GetAsync_ByKey_IgnoresCase(string key)
    {
        _repository.GetAllAsync(Arg.Any<CancellationToken>()).Returns(new List<ScopeLevelDto> { System, Tenant });

        (await _sut.GetAsync(key)).Should().Be(Tenant);
    }

    [Fact]
    public async Task GetAsync_ById_ReturnsLevelOrNull()
    {
        _repository.GetAllAsync(Arg.Any<CancellationToken>()).Returns(new List<ScopeLevelDto> { System, Tenant });

        (await _sut.GetAsync(System.Id)).Should().Be(System);
        (await _sut.GetAsync(Guid.NewGuid())).Should().BeNull();
        (await _sut.GetAsync("workspace")).Should().BeNull();
    }

    [Fact]
    public async Task Invalidate_NextReadLoadsAgain()
    {
        _repository.GetAllAsync(Arg.Any<CancellationToken>())
            .Returns(new List<ScopeLevelDto> { System }, new List<ScopeLevelDto> { System, Tenant });
        await _sut.GetAllAsync();

        _sut.Invalidate();

        (await _sut.GetAllAsync()).Should().Equal(System, Tenant);
    }
}
