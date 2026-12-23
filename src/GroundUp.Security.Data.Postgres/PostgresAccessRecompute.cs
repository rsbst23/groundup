using GroundUp.Security.Core;
using GroundUp.Security.Core.Configuration;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Security.Data.Postgres;

/// <summary><see cref="IAccessRecompute"/> on the app's context (GU-40): see <see cref="AccessRecomputer"/>.</summary>
public sealed class PostgresAccessRecompute : IAccessRecompute
{
    private readonly DbContext _context;
    private readonly SecurityOptions _options;

    /// <summary>Initializes a new instance of the <see cref="PostgresAccessRecompute"/> class.</summary>
    public PostgresAccessRecompute(DbContext context, SecurityOptions options)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    /// <inheritdoc />
    public Task RecomputeAsync(Guid scopeId, string itemType, IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(itemType);
        ArgumentNullException.ThrowIfNull(itemIds);
        return AccessRecomputer.RecomputeAsync(_context, _options, scopeId, itemType, itemIds, cancellationToken);
    }
}
