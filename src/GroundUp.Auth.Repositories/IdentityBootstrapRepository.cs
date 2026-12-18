using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using GroundUp.Auth.Repositories.Scopes;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Repositories;

/// <summary>
/// <see cref="IIdentityBootstrapRepository"/> over EF Core.
/// <para>
/// SYSTEM BYPASS: every query uses <c>DbContext.Set&lt;T&gt;()</c> without a tenant filter, on purpose
/// (see the interface). Database-agnostic: unique violations are recognized through
/// <see cref="IUniqueConstraintDetector"/>, registered by the provider project.
/// </para>
/// </summary>
public sealed class IdentityBootstrapRepository : IIdentityBootstrapRepository
{
    private readonly DbContext _context;
    private readonly IUniqueConstraintDetector _uniqueConstraintDetector;
    private readonly AuthScopeLevels _levels;

    /// <summary>
    /// Initializes a new instance of <see cref="IdentityBootstrapRepository"/>.
    /// </summary>
    /// <param name="context">The auth database context.</param>
    /// <param name="uniqueConstraintDetector">Recognizes unique-constraint violations for the provider.</param>
    /// <param name="levels">The System and Tenant level ids (GU-105).</param>
    public IdentityBootstrapRepository(DbContext context, IUniqueConstraintDetector uniqueConstraintDetector, AuthScopeLevels levels)
    {
        _context = context;
        _uniqueConstraintDetector = uniqueConstraintDetector;
        _levels = levels;
    }

    /// <inheritdoc />
    public async Task<Guid?> FindRoleIdByNameAsync(string roleName, CancellationToken cancellationToken = default)
        => await _context.Set<Role>().AsNoTracking()
            .Where(r => r.IsBuiltIn && r.Name == roleName)
            .Select(r => (Guid?)r.Id)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> RoleExistsAsync(string roleName, CancellationToken cancellationToken = default)
        => _context.Set<Role>().AsNoTracking().AnyAsync(r => r.IsBuiltIn && r.Name == roleName, cancellationToken);

    /// <inheritdoc />
    public async Task<UserDto?> FindUserByEmailAsync(string email, CancellationToken cancellationToken = default)
        => await _context.Set<User>().AsNoTracking()
            // The first System Admin is a shared-realm account (GU-69)
            .Where(u => u.RealmName == null && u.Email == email)
            .Select(u => new UserDto(u.Id, u.ExternalUserId, u.Email, u.DisplayName, u.IsActive, u.MergedIntoUserId, u.RealmName))
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> TenantExistsAsync(Guid tenantId, CancellationToken cancellationToken = default)
        => _context.Set<Tenant>().AsNoTracking().AnyAsync(t => t.Id == tenantId, cancellationToken);

    /// <inheritdoc />
    public Task<bool> AnyUserHasRoleAsync(string roleName, CancellationToken cancellationToken = default)
        => _context.Set<UserRole>().AsNoTracking().AnyAsync(ur => ur.Role.IsBuiltIn && ur.Role.Name == roleName, cancellationToken);

    /// <inheritdoc />
    public async Task<Guid?> GetFirstUserIdWithRoleAsync(string roleName, CancellationToken cancellationToken = default)
        => await _context.Set<UserRole>().AsNoTracking()
            .Where(ur => ur.Role.IsBuiltIn && ur.Role.Name == roleName)
            .OrderBy(ur => ur.UserId)
            .Select(ur => (Guid?)ur.UserId)
            .FirstOrDefaultAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<OperationResult<Guid>> EnsureSuperAdminAsync(
        SuperAdminRecord record, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);

        try
        {
            // User (by email)
            var userId = await _context.Set<User>()
                .Where(u => u.Email == record.Email)
                .Select(u => (Guid?)u.Id)
                .FirstOrDefaultAsync(cancellationToken);

            if (userId is null)
            {
                var user = new User
                {
                    Email = record.Email,
                    DisplayName = record.DisplayName,
                    ExternalUserId = record.ExternalUserId,
                    IsActive = true
                };
                _context.Set<User>().Add(user);
                await _context.SaveChangesAsync(cancellationToken);
                userId = user.Id;
            }

            // Membership
            var levelId = await _levels.LevelIdForAsync(record.TenantId, cancellationToken);
            var hasMembership = await _context.Set<Membership>()
                .AnyAsync(m => m.UserId == userId && m.LevelId == levelId && m.ScopeId == record.TenantId, cancellationToken);
            if (!hasMembership)
            {
                _context.Set<Membership>().Add(new Membership
                {
                    UserId = userId.Value,
                    LevelId = levelId,
                    ScopeId = record.TenantId,
                    ExternalUserId = record.ExternalUserId,
                    Status = MembershipStatus.Active
                });
                await _context.SaveChangesAsync(cancellationToken);
            }

            // Role assignment
            var hasRole = await _context.Set<UserRole>()
                .AnyAsync(ur => ur.UserId == userId && ur.RoleId == record.RoleId, cancellationToken);
            if (!hasRole)
            {
                _context.Set<UserRole>().Add(new UserRole
                {
                    UserId = userId.Value,
                    RoleId = record.RoleId,
                    LevelId = levelId,
                    ScopeId = record.TenantId,
                    Source = RoleAssignmentSource.Provisioning
                });
                await _context.SaveChangesAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
            return OperationResult<Guid>.Ok(userId.Value);
        }
        catch (DbUpdateException ex) when (_uniqueConstraintDetector.IsUniqueConstraintViolation(ex))
        {
            // The transaction rolls back when disposed; detach the rejected rows so the context stays usable
            _context.ChangeTracker.Clear();
            return OperationResult<Guid>.Fail(
                "A System Admin user already exists with conflicting attributes.", 409, ErrorCodes.Conflict);
        }
    }
}
