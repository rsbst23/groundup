using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Core.Permissions;
using GroundUp.Auth.Core.Roles;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Data.Postgres.Seeders;

/// <summary>
/// Creates and updates the roles applications define in code (GU-113, <see cref="IBuiltInRoleProvider"/>).
/// Each role gets a policy of the same name; both are owned at System, so every organization and scope
/// below sees them read-only. At every start the policy's permissions are made equal to the definition's
/// (added, removed, set to Allow), and the role's description follows the definition. Nothing is ever
/// deleted: a role no definition lists stays, and a held role is never taken away. Idempotent.
/// <para>
/// Runs after the permission and level Admin seeders. A definition that names an unknown level or
/// permission stops the start with every problem listed.
/// </para>
/// </summary>
public sealed class BuiltInRoleSeeder : IDataSeeder
{
    private readonly AuthDbContext _dbContext;
    private readonly BuiltInRoleCatalog _roles;
    private readonly PermissionCatalog _permissions;
    private readonly IScopeLevelRegistry _levels;
    private readonly ILogger<BuiltInRoleSeeder> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BuiltInRoleSeeder"/> class.
    /// </summary>
    /// <param name="dbContext">The auth database context.</param>
    /// <param name="roles">The merged built-in role definitions.</param>
    /// <param name="permissions">The permission catalogue (seeded by order 10).</param>
    /// <param name="levels">The registered scope levels.</param>
    /// <param name="logger">Logs created roles and changed permissions.</param>
    public BuiltInRoleSeeder(
        AuthDbContext dbContext,
        BuiltInRoleCatalog roles,
        PermissionCatalog permissions,
        IScopeLevelRegistry levels,
        ILogger<BuiltInRoleSeeder> logger)
    {
        _dbContext = dbContext;
        _roles = roles;
        _permissions = permissions;
        _levels = levels;
        _logger = logger;
    }

    /// <inheritdoc />
    public int Order => 30;

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">A definition is not sound; the message lists every problem.</exception>
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        if (_roles.All.Count == 0)
        {
            return;
        }

        var levels = await _levels.GetAllAsync(cancellationToken);
        var problems = _roles.Problems.Concat(_roles.ValidateAgainst(_permissions, levels.Select(l => l.Key).ToList())).ToList();
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(
                $"The built-in roles have {problems.Count} problem(s):{Environment.NewLine} - "
                + string.Join($"{Environment.NewLine} - ", problems));
        }

        var system = levels.First(l => l.Key == ScopeLevelKeys.System);
        var keys = _roles.All.SelectMany(r => r.PermissionKeys).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var permissionRows = await _dbContext.Permissions
            .Where(p => keys.Contains(p.Key))
            .ToDictionaryAsync(p => p.Key, StringComparer.OrdinalIgnoreCase, cancellationToken);
        var missing = keys.Where(k => !permissionRows.ContainsKey(k)).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidOperationException(
                $"The built-in roles need permissions that are not in the database yet: {string.Join(", ", missing)}. The permission seeder runs first (order 10).");
        }

        foreach (var definition in _roles.All)
        {
            var level = levels.First(l => l.Key == definition.AssignableLevelKey);
            var policy = await SeedPolicyAsync(definition, system.Id, permissionRows, cancellationToken);
            await SeedRoleAsync(definition, system.Id, level.Id, policy, cancellationToken);
        }

        if (_dbContext.ChangeTracker.HasChanges())
        {
            await _dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task<Policy> SeedPolicyAsync(
        BuiltInRoleDefinition definition,
        Guid systemLevelId,
        IReadOnlyDictionary<string, Permission> permissionRows,
        CancellationToken cancellationToken)
    {
        var policy = await _dbContext.Policies
            .Include(p => p.PolicyPermissions)
            .FirstOrDefaultAsync(
                p => p.OwnerLevelId == systemLevelId && p.OwnerScopeId == ScopeIds.System && p.Name == definition.Name,
                cancellationToken);
        var description = $"The permissions of the {definition.Name} role. Defined by the application's code: it changes with the application, not here.";
        if (policy is null)
        {
            policy = new Policy
            {
                Name = definition.Name,
                Description = description,
                OwnerLevelId = systemLevelId,
                OwnerScopeId = ScopeIds.System
            };
            _dbContext.Policies.Add(policy);
            _logger.LogInformation("Built-in policy {PolicyName} created", definition.Name);
        }
        else if (policy.Description != description)
        {
            policy.Description = description;
        }

        var wanted = definition.PermissionKeys.Select(k => permissionRows[k]).ToDictionary(p => p.Id);
        foreach (var row in policy.PolicyPermissions.Where(pp => !wanted.ContainsKey(pp.PermissionId)).ToList())
        {
            _dbContext.PolicyPermissions.Remove(row);
            _logger.LogInformation("Permission removed from built-in policy {PolicyName}", definition.Name);
        }

        foreach (var permission in wanted.Values)
        {
            var existing = policy.PolicyPermissions.FirstOrDefault(pp => pp.PermissionId == permission.Id);
            if (existing is null)
            {
                _dbContext.PolicyPermissions.Add(new PolicyPermission { Policy = policy, PermissionId = permission.Id, Effect = PermissionEffect.Allow });
            }
            else if (existing.Effect != PermissionEffect.Allow)
            {
                existing.Effect = PermissionEffect.Allow;
            }
        }

        return policy;
    }

    private async Task SeedRoleAsync(
        BuiltInRoleDefinition definition,
        Guid systemLevelId,
        Guid assignableLevelId,
        Policy policy,
        CancellationToken cancellationToken)
    {
        var role = await _dbContext.Roles
            .Include(r => r.RolePolicies)
            .FirstOrDefaultAsync(
                r => !r.IsBuiltIn && r.OwnerLevelId == systemLevelId && r.OwnerScopeId == ScopeIds.System && r.Name == definition.Name,
                cancellationToken);
        if (role is null)
        {
            role = new Role
            {
                Name = definition.Name,
                Description = definition.Description,
                RoleType = RoleType.Application,
                OwnerLevelId = systemLevelId,
                OwnerScopeId = ScopeIds.System,
                AssignableLevelId = assignableLevelId,
                IsBuiltIn = false
            };
            _dbContext.Roles.Add(role);
            _logger.LogInformation("Built-in role {RoleName} created", definition.Name);
        }
        else
        {
            if (role.Description != definition.Description)
            {
                role.Description = definition.Description;
            }

            if (role.AssignableLevelId != assignableLevelId)
            {
                // Held roles keep their meaning: moving a role to another level is a decision for a person
                _logger.LogWarning(
                    "Built-in role {RoleName} is assignable at another level than its definition says; it is left as it is",
                    definition.Name);
            }
        }

        if (!role.RolePolicies.Any(rp => rp.Policy == policy || rp.PolicyId == policy.Id && policy.Id != Guid.Empty))
        {
            _dbContext.RolePolicies.Add(new RolePolicy { Role = role, Policy = policy });
        }
    }
}
