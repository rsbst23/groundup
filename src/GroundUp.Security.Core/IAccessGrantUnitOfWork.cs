using GroundUp.Data.Abstractions;

namespace GroundUp.Security.Core;

/// <summary>
/// The unit of work of the context that holds the grants (GU-40): a grant, its recompute and its event are saved in one
/// transaction. <c>IUnitOfWork</c> is the auth module's, so the security module has its own, registered by
/// <c>AddGroundUpSecurityPostgres&lt;TContext&gt;</c>.
/// </summary>
public interface IAccessGrantUnitOfWork : IUnitOfWork
{
}
