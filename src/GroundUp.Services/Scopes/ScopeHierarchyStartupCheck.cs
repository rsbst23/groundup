using GroundUp.Core.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GroundUp.Services.Scopes;

/// <summary>
/// Stops the application at startup when a registered level has no <see cref="IScopeHierarchy"/>:
/// without one, no scope of that level can be found, so every check there would fail later and quietly.
/// </summary>
public sealed class ScopeHierarchyStartupCheck : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOptions<ScopeLevelOptions> _options;

    /// <summary>
    /// Initializes a new instance of the <see cref="ScopeHierarchyStartupCheck"/> class.
    /// </summary>
    /// <param name="scopeFactory">Creates a scope to resolve the (scoped) hierarchies.</param>
    /// <param name="options">The registered levels.</param>
    public ScopeHierarchyStartupCheck(IServiceScopeFactory scopeFactory, IOptions<ScopeLevelOptions> options)
    {
        _scopeFactory = scopeFactory;
        _options = options;
    }

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var served = scope.ServiceProvider.GetServices<IScopeHierarchy>()
            .Select(h => h.LevelKey)
            .ToHashSet(StringComparer.Ordinal);

        var missing = _options.Value.GetDefinitions()
            .Select(d => d.Key)
            .Where(key => !served.Contains(key))
            .ToList();

        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"No scope hierarchy is registered for the level(s) {string.Join(", ", missing)}. " +
                "Register one with services.AddScopeHierarchy<T>().");
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
