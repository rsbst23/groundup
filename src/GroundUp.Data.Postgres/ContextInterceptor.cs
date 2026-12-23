using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace GroundUp.Data.Postgres;

/// <summary>
/// An interceptor a module adds to <typeparamref name="TContext"/> (GU-40: object-level security recomputes on save).
/// <see cref="PostgresServiceCollectionExtensions.AddGroundUpPostgres{TContext}"/> adds every one registered for the
/// context, whatever the order of the registrations.
/// </summary>
/// <typeparam name="TContext">The context the interceptor is for.</typeparam>
public sealed class ContextInterceptor<TContext>
    where TContext : DbContext
{
    /// <summary>Initializes a new instance of the <see cref="ContextInterceptor{TContext}"/> class.</summary>
    public ContextInterceptor(IInterceptor interceptor)
    {
        Interceptor = interceptor ?? throw new ArgumentNullException(nameof(interceptor));
    }

    /// <summary>The interceptor.</summary>
    public IInterceptor Interceptor { get; }
}
