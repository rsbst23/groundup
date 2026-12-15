using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Scopes;

namespace GroundUp.Auth.Services.Scopes;

/// <summary>
/// The implicit role a person holds at a scope (GU-116 walkthrough): the scope's implicit role when
/// they qualify at its parent, for <c>GET /auth/me</c>, so a client can say which role they have here
/// and where it comes from. No permission check: it describes the caller's own access.
/// </summary>
public sealed class HeldImplicitRole
{
    private readonly IScopeImplicitRoleRepository _implicitRoles;
    private readonly ImplicitAccess _implicitAccess;
    private readonly IRoleRepository _roles;

    /// <summary>Initializes a new instance of the <see cref="HeldImplicitRole"/> class.</summary>
    public HeldImplicitRole(IScopeImplicitRoleRepository implicitRoles, ImplicitAccess implicitAccess, IRoleRepository roles)
    {
        _implicitRoles = implicitRoles;
        _implicitAccess = implicitAccess;
        _roles = roles;
    }

    /// <summary>The implicit role the user holds at the chain's scope, or null when there is none or they do not qualify.</summary>
    /// <param name="userId">The user.</param>
    /// <param name="chain">The scope's chain, the scope first.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    public async Task<ImplicitRoleDto?> FindAsync(Guid userId, ScopeChain chain, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(chain);

        // [S, P, ..., System]: only a scope with a parent below System has an implicit role
        if (userId == Guid.Empty || chain.Nodes.Count < 3
            || await _implicitRoles.GetAsync(chain.Scope.Scope, cancellationToken) is not { } row
            || !await _implicitAccess.QualifiesAtAsync(userId, new ScopeChain(chain.Nodes.Skip(1).ToList()), cancellationToken))
        {
            return null;
        }

        if (await _roles.GetAtAsync(row.RoleId, chain, cancellationToken) is not { Success: true, Data: { } role })
        {
            return null;
        }

        var parent = chain.Nodes[1];
        return new ImplicitRoleDto(
            role.Id, role.Name, role.OwnerLevelKey, role.OwnerScopeId, role.OwnerName,
            parent.LevelKey, parent.Scope.ScopeId, parent.Name);
    }
}
