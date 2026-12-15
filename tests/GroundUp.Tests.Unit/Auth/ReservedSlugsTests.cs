using FluentAssertions;
using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Services;
using GroundUp.Auth.Services.Configuration;
using GroundUp.Core.Results;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace GroundUp.Tests.Unit.Auth;

/// <summary>
/// GU-117: the slugs no organization may have (the framework's and the application's, ignoring case),
/// and the startup warning for organizations that already have one.
/// </summary>
public sealed class ReservedSlugsTests
{
    [Theory]
    [InlineData("api")]
    [InlineData("ADMIN")]
    [InlineData(" system ")]
    [InlineData("s")]
    public void IsReserved_BuiltIn_True(string slug)
        => new ReservedSlugs(applicationSlugs: null).IsReserved(slug).Should().BeTrue();

    [Fact]
    public void IsReserved_TheApplicationsWords_AddedToTheBuiltIn()
    {
        var reserved = new ReservedSlugs(Options.Create(new AuthOptions { ReservedSlugs = ["Projects", " for-you ", ""] }));

        reserved.IsReserved("projects").Should().BeTrue();
        reserved.IsReserved("FOR-YOU").Should().BeTrue();
        reserved.IsReserved("api").Should().BeTrue();
        reserved.All.Should().HaveCount(AuthReservedSlugs.BuiltIn.Count + 2, "a blank word is ignored");
    }

    [Theory]
    [InlineData("acme")]
    [InlineData("admin-2")]
    [InlineData("")]
    public void IsReserved_AnyOtherSlug_False(string slug)
        => new ReservedSlugs(applicationSlugs: null).IsReserved(slug).Should().BeFalse();

    [Fact]
    public async Task StartupCheck_AnOrganizationWithAReservedSlug_AWarningPerOrganization()
    {
        var tenants = Substitute.For<ITenantRepository>();
        var adminOrg = Tenant("admin");
        tenants.GetBySlugsBypassFilterAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .Returns(OperationResult<List<TenantDto>>.Ok([adminOrg]));
        var logger = new ListLogger<ReservedSlugStartupCheck>();

        await Check(tenants, logger).StartAsync(CancellationToken.None);

        logger.Entries.Should().ContainSingle(e => e.Level == LogLevel.Warning && e.Message.Contains(adminOrg.Id.ToString()) && e.Message.Contains("admin"));
        await tenants.Received(1).GetBySlugsBypassFilterAsync(
            Arg.Is<IReadOnlyCollection<string>>(s => s.Contains("admin") && s.Contains("projects")), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task StartupCheck_TheDatabaseCannotBeRead_StartsAnyway()
    {
        var tenants = Substitute.For<ITenantRepository>();
        tenants.GetBySlugsBypassFilterAsync(Arg.Any<IReadOnlyCollection<string>>(), Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("relation does not exist"));
        var logger = new ListLogger<ReservedSlugStartupCheck>();

        var start = () => Check(tenants, logger).StartAsync(CancellationToken.None);

        await start.Should().NotThrowAsync();
        logger.Entries.Should().NotContain(e => e.Level >= LogLevel.Warning);
    }

    private static ReservedSlugStartupCheck Check(ITenantRepository tenants, ILogger<ReservedSlugStartupCheck> logger)
    {
        var services = new ServiceCollection().AddSingleton(tenants).BuildServiceProvider();
        return new ReservedSlugStartupCheck(
            services.GetRequiredService<IServiceScopeFactory>(), new ReservedSlugs(["projects"]), logger);
    }

    private static TenantDto Tenant(string slug)
        => new(Guid.NewGuid(), slug, slug, GroundUp.Auth.Core.Enums.TenantType.Standard, GroundUp.Auth.Core.Enums.OnboardingMode.InviteOnly, null, null, true);

    private sealed class ListLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception)));
    }
}
