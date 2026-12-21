using GroundUp.Auth.Core;
using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Repositories.Mappers;
using GroundUp.Core;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IEnterpriseOrganizationRepository"/> (GU-69). Database-agnostic: the lock is an
/// <c>ExecuteUpdate</c>, unique violations are recognized through <see cref="IUniqueConstraintDetector"/>.
/// </summary>
public sealed class EnterpriseOrganizationRepository : IEnterpriseOrganizationRepository
{
    private readonly DbContext _context;
    private readonly IUniqueConstraintDetector _uniqueConstraints;

    /// <summary>
    /// Initializes a new instance of <see cref="EnterpriseOrganizationRepository"/>.
    /// </summary>
    public EnterpriseOrganizationRepository(DbContext context, IUniqueConstraintDetector uniqueConstraints)
    {
        _context = context;
        _uniqueConstraints = uniqueConstraints;
    }

    private IQueryable<Tenant> EnterpriseTenants => _context.Set<Tenant>().IgnoreQueryFilters()
        .Where(t => t.TenantType == TenantType.Enterprise && !t.IsDeleted);

    /// <inheritdoc />
    public async Task LockCreationAsync(CancellationToken cancellationToken = default)
        // A write that changes nothing (UpdatedAt to itself) still takes the row lock until the transaction ends;
        // ExecuteUpdate bypasses the audit interceptor, so the audit fields stay as they are (G10)
        => await _context.Set<Tenant>().IgnoreQueryFilters()
            .Where(t => t.Id == AuthRoleNames.SystemTenantId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.UpdatedAt, t => t.UpdatedAt), cancellationToken);

    /// <inheritdoc />
    public Task<int> CountAsync(CancellationToken cancellationToken = default)
        => EnterpriseTenants.CountAsync(cancellationToken);

    /// <inheritdoc />
    public Task<int> CountCreatedByAsync(string createdBy, CancellationToken cancellationToken = default)
        => EnterpriseTenants.CountAsync(t => t.CreatedBy == createdBy, cancellationToken);

    /// <inheritdoc />
    public Task<bool> IsCreatedByAsync(Guid tenantId, string createdBy, CancellationToken cancellationToken = default)
        => EnterpriseTenants.AnyAsync(t => t.Id == tenantId && t.CreatedBy == createdBy, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TenantDto>> ListCreatedByAsync(string createdBy, CancellationToken cancellationToken = default)
        => (await EnterpriseTenants.AsNoTracking()
                .Where(t => t.CreatedBy == createdBy && t.IsActive && t.ProvisioningStartedAt == null)
                .OrderBy(t => t.Name)
                .ToListAsync(cancellationToken))
            .Select(AuthTenantMapper.ToDto).ToList();

    /// <inheritdoc />
    public Task<bool> HasAcceptedFirstAdminAsync(Guid tenantId, CancellationToken cancellationToken = default)
        => _context.Set<Invitation>().AnyAsync(
            i => i.TenantId == tenantId && i.Kind == InvitationKind.FirstAdmin && i.Status == InvitationStatus.Accepted, cancellationToken);

    /// <inheritdoc />
    public async Task<OperationResult<TenantDto>> AddProvisioningAsync(
        string name, string slug, DateTime startedAt, CancellationToken cancellationToken = default)
    {
        var entity = new Tenant
        {
            Name = name,
            Slug = slug,
            TenantType = TenantType.Enterprise,
            OnboardingMode = OnboardingMode.InviteOnly,
            IsActive = false,
            ProvisioningStartedAt = startedAt
        };

        // The id is generated on Add (UUID v7), so the realm name can come from it before the row is saved
        _context.Set<Tenant>().Add(entity);
        entity.RealmName = EnterpriseRealmNames.For(entity.Id);

        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (_uniqueConstraints.IsUniqueConstraintViolation(ex))
        {
            _context.Entry(entity).State = EntityState.Detached;
            return OperationResult<TenantDto>.Fail("An organization already uses this slug.", 409, "SLUG_COLLISION");
        }

        return OperationResult<TenantDto>.Ok(AuthTenantMapper.ToDto(entity), statusCode: 201);
    }

    /// <inheritdoc />
    public async Task<OperationResult> ActivateAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var activated = await _context.Set<Tenant>().IgnoreQueryFilters()
            .Where(t => t.Id == tenantId && t.ProvisioningStartedAt != null)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.IsActive, true)
                .SetProperty(t => t.ProvisioningStartedAt, (DateTime?)null)
                .SetProperty(t => t.UpdatedAt, now),
                cancellationToken);

        return activated == 1
            ? OperationResult.Ok()
            : OperationResult.Fail("The organization is not being created.", 409, ErrorCodes.Conflict);
    }

    /// <inheritdoc />
    public async Task<OperationResult> RemoveProvisioningAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var tenant = await _context.Set<Tenant>().IgnoreQueryFilters().AsNoTracking()
            .Where(t => t.Id == tenantId)
            .Select(t => new { t.RealmName, t.ProvisioningStartedAt })
            .FirstOrDefaultAsync(cancellationToken);
        if (tenant is null)
        {
            return OperationResult.Ok();
        }

        if (tenant.ProvisioningStartedAt is null)
        {
            return OperationResult.Fail("An organization that finished being created is not removed this way.", 409, ErrorCodes.Conflict);
        }

        // Hard deletes (ExecuteDelete bypasses soft delete): nothing of a creation that did not finish stays
        await _context.Set<Invitation>().IgnoreQueryFilters().Where(i => i.TenantId == tenantId).ExecuteDeleteAsync(cancellationToken);
        await _context.Set<UserRole>().IgnoreQueryFilters().Where(ur => ur.ScopeId == tenantId).ExecuteDeleteAsync(cancellationToken);
        await _context.Set<Membership>().IgnoreQueryFilters().Where(m => m.ScopeId == tenantId).ExecuteDeleteAsync(cancellationToken);
        if (tenant.RealmName is { } realmName)
        {
            // The realm's pending users (its first admin); nobody has signed in through a realm being created
            await _context.Set<User>().Where(u => u.RealmName == realmName && u.ExternalUserId == null)
                .ExecuteDeleteAsync(cancellationToken);
        }

        await _context.Set<Tenant>().IgnoreQueryFilters()
            .Where(t => t.Id == tenantId && t.ProvisioningStartedAt != null)
            .ExecuteDeleteAsync(cancellationToken);
        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult<TenantDto>> GetAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var entity = await EnterpriseTenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, cancellationToken);
        return entity is null
            ? OperationResult<TenantDto>.NotFound("Enterprise organization not found.")
            : OperationResult<TenantDto>.Ok(AuthTenantMapper.ToDto(entity));
    }

    /// <inheritdoc />
    public async Task<OperationResult<InvitationDto>> GetFirstAdminInvitationAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var invitation = await _context.Set<Invitation>().AsNoTracking()
            .Where(i => i.TenantId == tenantId && i.Kind == InvitationKind.FirstAdmin)
            .OrderByDescending(i => i.CreatedAt)
            .Select(i => new InvitationDto(
                i.Id, i.TenantId, i.Email, i.RoleId,
                _context.Set<Role>().Where(r => r.Id == i.RoleId).Select(r => r.Name).FirstOrDefault(),
                i.UserId, i.CreatedByUserId, i.ExpiresAt,
                i.Status == InvitationStatus.Pending && i.ExpiresAt <= now ? InvitationStatus.Expired : i.Status,
                i.AcceptedByUserId, i.AcceptedAt, i.RevokedAt, i.CreatedAt, i.Kind))
            .FirstOrDefaultAsync(cancellationToken);

        return invitation is null
            ? OperationResult<InvitationDto>.NotFound("The organization has no first-admin invitation.")
            : OperationResult<InvitationDto>.Ok(invitation);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<TenantDto>> ListStaleProvisioningAsync(DateTime startedBefore, CancellationToken cancellationToken = default)
        => (await EnterpriseTenants.AsNoTracking()
                .Where(t => t.ProvisioningStartedAt != null && t.ProvisioningStartedAt < startedBefore)
                .OrderBy(t => t.ProvisioningStartedAt)
                .ToListAsync(cancellationToken))
            .Select(AuthTenantMapper.ToDto).ToList();

    /// <inheritdoc />
    public async Task<IReadOnlyList<TenantDto>> ListActiveAsync(CancellationToken cancellationToken = default)
        => (await EnterpriseTenants.AsNoTracking()
                .Where(t => t.IsActive && t.ProvisioningStartedAt == null && t.RealmName != null)
                .OrderBy(t => t.Id)
                .ToListAsync(cancellationToken))
            .Select(AuthTenantMapper.ToDto).ToList();

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListRealmNamesAsync(CancellationToken cancellationToken = default)
        => await EnterpriseTenants.AsNoTracking()
            .Where(t => (t.IsActive || t.ProvisioningStartedAt != null) && t.RealmName != null)
            .OrderBy(t => t.Id)
            .Select(t => t.RealmName!)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public Task<bool> HasActiveMemberAsync(Guid tenantId, CancellationToken cancellationToken = default)
        => _context.Set<Membership>().AnyAsync(m => m.ScopeId == tenantId && m.Status == MembershipStatus.Active, cancellationToken);

    /// <inheritdoc />
    public async Task<IReadOnlyList<TenantDto>> ListRegistrationToCloseAsync(CancellationToken cancellationToken = default)
        => (await EnterpriseTenants.AsNoTracking()
                .Where(t => t.IsActive && t.ProvisioningStartedAt == null && t.RealmName != null && t.RegistrationClosedAt == null)
                .Where(t => _context.Set<Invitation>().Any(i =>
                    i.TenantId == t.Id && i.Kind == InvitationKind.FirstAdmin && i.Status == InvitationStatus.Accepted))
                .OrderBy(t => t.Id)
                .ToListAsync(cancellationToken))
            .Select(AuthTenantMapper.ToDto).ToList();

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> ListTenantAdminIdentitiesAsync(
        Guid tenantId, string realmName, CancellationToken cancellationToken = default)
        // A built-in role held at the tenant is its level's Admin (the System Admin is held at System)
        => await (
                from ur in _context.Set<UserRole>().AsNoTracking()
                join r in _context.Set<Role>() on ur.RoleId equals r.Id
                join m in _context.Set<Membership>() on new { ur.UserId, ur.ScopeId } equals new { m.UserId, m.ScopeId }
                join u in _context.Set<User>() on ur.UserId equals u.Id
                where ur.ScopeId == tenantId && r.IsBuiltIn && m.Status == MembershipStatus.Active
                      && u.IsActive && u.RealmName == realmName && u.ExternalUserId != null
                select u.ExternalUserId!)
            .Distinct()
            .OrderBy(id => id)
            .ToListAsync(cancellationToken);

    /// <inheritdoc />
    public async Task<OperationResult> UpdateSignInAsync(
        Guid tenantId, JoinPolicy joinPolicy, string? identityProviderAlias, CancellationToken cancellationToken = default)
    {
        var now = DateTime.UtcNow;
        var updated = await EnterpriseTenants
            .Where(t => t.Id == tenantId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(t => t.JoinPolicy, joinPolicy)
                .SetProperty(t => t.IdentityProviderAlias, identityProviderAlias)
                .SetProperty(t => t.UpdatedAt, now),
                cancellationToken);
        return updated == 1 ? OperationResult.Ok() : OperationResult.NotFound("Enterprise organization not found.");
    }

    /// <inheritdoc />
    public async Task MarkRegistrationClosedAsync(Guid tenantId, DateTime closedAt, CancellationToken cancellationToken = default)
        // ExecuteUpdate: only this column, whatever else a concurrent request changes on the row
        => await _context.Set<Tenant>().IgnoreQueryFilters()
            .Where(t => t.Id == tenantId && t.RegistrationClosedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RegistrationClosedAt, closedAt), cancellationToken);
}
