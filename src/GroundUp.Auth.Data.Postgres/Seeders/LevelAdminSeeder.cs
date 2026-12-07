using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Core.Abstractions;
using GroundUp.Core.Scopes;
using GroundUp.Data.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace GroundUp.Auth.Data.Postgres.Seeders;

/// <summary>
/// Ensures one built-in Admin role per registered scope level, owned at System and assignable at that
/// level (GU-105 design §4.2), named "{Level.Name} Admin": System Admin, Tenant Admin, and so on.
/// Built-in Admins have no policies; they pass every check where they are assigned. Idempotent;
/// renames a built-in Admin when its name changes (the System Admin and Tenant Admin rows of databases
/// seeded before task 7.4 become System Admin and Tenant Admin). Runs after the scope level seeder.
/// </summary>
public sealed class LevelAdminSeeder : IDataSeeder
{
    private readonly AuthDbContext _dbContext;
    private readonly IScopeLevelRegistry _levels;
    private readonly ILogger<LevelAdminSeeder> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="LevelAdminSeeder"/> class.
    /// </summary>
    /// <param name="dbContext">The auth database context.</param>
    /// <param name="levels">The registered scope levels (synced by the scope level seeder, order 1).</param>
    /// <param name="logger">Logs created and renamed roles.</param>
    public LevelAdminSeeder(AuthDbContext dbContext, IScopeLevelRegistry levels, ILogger<LevelAdminSeeder> logger)
    {
        _dbContext = dbContext;
        _levels = levels;
        _logger = logger;
    }

    /// <inheritdoc />
    public int Order => 20;

    /// <inheritdoc />
    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var levels = await _levels.GetAllAsync(cancellationToken);
        var system = levels.FirstOrDefault(l => l.Key == ScopeLevelKeys.System);
        if (system is null)
        {
            _logger.LogWarning("Built-in Admin roles not seeded: the scope levels are not in the database yet");
            return;
        }

        var existing = await _dbContext.Roles
            .Where(r => r.IsBuiltIn && r.OwnerLevelId == system.Id && r.OwnerScopeId == ScopeIds.System)
            .ToListAsync(cancellationToken);

        foreach (var level in levels)
        {
            var name = AuthRoleNames.AdminOf(level.Name);
            var role = existing.FirstOrDefault(r => r.AssignableLevelId == level.Id);
            if (role is null)
            {
                _dbContext.Roles.Add(new Role
                {
                    Name = name,
                    Description = level.Key == ScopeLevelKeys.System
                        ? "Full system access. Bypasses all permission checks."
                        : $"Full access within the {level.Name.ToLowerInvariant()} where it is assigned.",
                    RoleType = level.Key == ScopeLevelKeys.System ? RoleType.System : RoleType.Application,
                    OwnerLevelId = system.Id,
                    OwnerScopeId = ScopeIds.System,
                    AssignableLevelId = level.Id,
                    IsBuiltIn = true
                });
                _logger.LogInformation("Built-in role {RoleName} created for the {LevelKey} level", name, level.Key);
            }
            else if (role.Name != name)
            {
                _logger.LogInformation("Built-in role {OldName} renamed {RoleName}", role.Name, name);
                role.Name = name;
            }
        }

        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
