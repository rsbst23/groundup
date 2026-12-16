using GroundUp.Auth.Core.Permissions;
using Microsoft.Extensions.Hosting;

namespace GroundUp.Auth.Services;

/// <summary>
/// Stops the application at startup when the permission catalogue is not sound (GU-118): a key that
/// breaks the convention, a duplicate, a missing description or translator note, or a <c>requires</c>
/// that names an unknown key or forms a cycle. The message names every problem, so one start shows
/// them all. The convention tests catch the same things in the build; this catches a provider an
/// application registers that no test covers.
/// </summary>
public sealed class PermissionCatalogStartupValidator : IHostedService
{
    private readonly PermissionCatalog _catalog;

    /// <summary>
    /// Initializes a new instance of <see cref="PermissionCatalogStartupValidator"/>.
    /// </summary>
    /// <param name="catalog">The merged catalogue of every registered provider.</param>
    public PermissionCatalogStartupValidator(PermissionCatalog catalog)
    {
        _catalog = catalog;
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">The catalogue has problems.</exception>
    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_catalog.IsValid)
        {
            throw new InvalidOperationException(
                $"The permission catalogue has {_catalog.Problems.Count} problem(s):{Environment.NewLine} - "
                + string.Join($"{Environment.NewLine} - ", _catalog.Problems));
        }

        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
