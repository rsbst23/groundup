using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Results;

namespace GroundUp.Auth.Services.Roles;

/// <inheritdoc cref="IBuiltInRoleResolver" />
public sealed class BuiltInRoleResolver : IBuiltInRoleResolver
{
    private readonly IRoleRepository _roles;

    /// <summary>
    /// Initializes a new instance of the <see cref="BuiltInRoleResolver"/> class.
    /// </summary>
    /// <param name="roles">The role repository.</param>
    public BuiltInRoleResolver(IRoleRepository roles)
    {
        _roles = roles;
    }

    /// <inheritdoc />
    public Task<OperationResult<Guid>> FindRoleIdAsync(string name, CancellationToken cancellationToken = default)
        => string.IsNullOrWhiteSpace(name)
            ? Task.FromResult(OperationResult<Guid>.NotFound("Role not found."))
            : _roles.FindSystemRoleIdAsync(name, cancellationToken);
}
