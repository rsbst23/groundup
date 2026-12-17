using GroundUp.Core.Results;

namespace GroundUp.Auth.Services.Roles;

/// <summary>
/// Finds the roles an application defines in code (<see cref="Core.Roles.IBuiltInRoleProvider"/>) by
/// name, so the application can give them out without reading the auth module's tables, for example as a
/// scope's implicit role (GU-113). No permission is needed: it only answers which role carries a name.
/// </summary>
public interface IBuiltInRoleResolver
{
    /// <summary>The id of the role owned at System with this name (case-insensitive).</summary>
    /// <param name="name">The role's name, as the provider defined it.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The id; 404 when no such role exists (it is seeded at startup).</returns>
    Task<OperationResult<Guid>> FindRoleIdAsync(string name, CancellationToken cancellationToken = default);
}
