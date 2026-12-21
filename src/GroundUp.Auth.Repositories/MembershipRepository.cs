using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Core.Entities;
using GroundUp.Auth.Core.Enums;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Auth.Repositories.Mappers;
using GroundUp.Core;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Core.Scopes;
using GroundUp.Repositories;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Repositories;

/// <summary>
/// <see cref="IMembershipRepository"/> over EF Core (GU-105). Database-agnostic: the recursive
/// subtree and the row locks go through <see cref="IMembershipTreeQuery"/>, from the data project.
/// </summary>
public sealed class MembershipRepository : IMembershipRepository
{
    private readonly DbContext _context;
    private readonly IMembershipTreeQuery _tree;

    /// <summary>
    /// Initializes a new instance of the <see cref="MembershipRepository"/> class.
    /// </summary>
    /// <param name="context">The auth database context.</param>
    /// <param name="tree">The subtree query and row locks.</param>
    public MembershipRepository(DbContext context, IMembershipTreeQuery tree)
    {
        _context = context;
        _tree = tree;
    }

    private DbSet<Membership> Memberships => _context.Set<Membership>();

    /// <inheritdoc />
    public async Task<OperationResult<MembershipDto>> GetAsync(Guid userId, ScopeRef scope, CancellationToken cancellationToken = default)
    {
        var levelId = scope.LevelId;
        var scopeId = scope.ScopeId;
        var entity = await Memberships.AsNoTracking()
            .FirstOrDefaultAsync(m => m.UserId == userId && m.LevelId == levelId && m.ScopeId == scopeId, cancellationToken);

        return entity is null
            ? OperationResult<MembershipDto>.NotFound("The user is not a member there.")
            : OperationResult<MembershipDto>.Ok(AuthMembershipMapper.ToMembershipDto(entity));
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<MembershipDto>>> GetForUserAsync(
        Guid userId, Guid? levelId = null, CancellationToken cancellationToken = default)
    {
        var query = Memberships.AsNoTracking().Where(m => m.UserId == userId);
        if (levelId is { } level)
        {
            query = query.Where(m => m.LevelId == level);
        }

        var entities = await query.ToListAsync(cancellationToken);
        return OperationResult<List<MembershipDto>>.Ok(entities.Select(AuthMembershipMapper.ToMembershipDto).ToList());
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<ScopePersonDto>>> ListPeopleAtAsync(
        ScopeRef scope, FilterParams filterParams, Guid? onlyUserId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        var levelId = scope.LevelId;
        var scopeId = scope.ScopeId;
        var options = new ListQueryOptions<Membership>
        {
            // Name only: a search by email would tell whether someone with that email is here
            Fields = new ListFieldMap<Membership>()
                .Sort("displayName", m => m.User.DisplayName)
                // The people a chip names, by id (GU-92B); never by email
                .Filter("userId", m => m.UserId)
                .Search(m => m.User.DisplayName),
            DefaultOrder = q => q.OrderBy(m => m.User.DisplayName),
            TieBreaker = m => m.UserId
        };
        var query = Memberships.AsNoTracking()
            .Where(m => m.LevelId == levelId && m.ScopeId == scopeId && m.Status == MembershipStatus.Active && m.User.IsActive);
        if (onlyUserId is { } userId)
        {
            query = query.Where(m => m.UserId == userId);
        }

        var paged = await query.ToPagedListAsync(
            filterParams with { SortBy = null },
            m => new { m.UserId, m.User.Email, m.User.DisplayName },
            options,
            cancellationToken);
        return OperationResult<PaginatedData<ScopePersonDto>>.Ok(new PaginatedData<ScopePersonDto>
        {
            Items = paged.Items.Select(m => new ScopePersonDto(m.UserId, NameOf(m.DisplayName, m.Email))).ToList(),
            PageNumber = paged.PageNumber,
            PageSize = paged.PageSize,
            TotalRecords = paged.TotalRecords
        });
    }

    /// <summary>The name to show: the display name, or the part of the email before <c>@</c> when there is none.</summary>
    private static string NameOf(string? displayName, string? email)
        => !string.IsNullOrWhiteSpace(displayName)
            ? displayName.Trim()
            : (email ?? string.Empty).Split('@')[0];

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<TenantMemberDto>>> ListAtAsync(
        ScopeRef scope, FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filterParams);
        var levelId = scope.LevelId;
        var scopeId = scope.ScopeId;
        var options = new ListQueryOptions<Membership>
        {
            Fields = new ListFieldMap<Membership>()
                // Nested fields (GU-92B): the Members list filters Name and Email through User
                .SortAndFilter("email", m => m.User.Email)
                .SortAndFilter("displayName", m => m.User.DisplayName)
                .SortAndFilter("status", m => m.Status)
                .Search(m => m.User.Email, m => m.User.DisplayName),
            DefaultOrder = q => q.OrderBy(m => m.User.Email),
            TieBreaker = m => m.UserId
        };

        var paged = await Memberships.AsNoTracking()
            .Where(m => m.LevelId == levelId && m.ScopeId == scopeId
                && (m.Status == MembershipStatus.Active || m.Status == MembershipStatus.Pending))
            .ToPagedListAsync(
                filterParams,
                m => new { m.UserId, m.User.Email, m.User.DisplayName, m.Status },
                options,
                cancellationToken);

        var userIds = paged.Items.Select(m => m.UserId).ToList();
        var assignments = await _context.Set<UserRole>().AsNoTracking()
            .Where(ur => ur.LevelId == levelId && ur.ScopeId == scopeId && userIds.Contains(ur.UserId))
            .Select(ur => new { ur.UserId, ur.RoleId, RoleName = ur.Role.Name, ur.Source })
            .ToListAsync(cancellationToken);

        return OperationResult<PaginatedData<TenantMemberDto>>.Ok(new PaginatedData<TenantMemberDto>
        {
            Items = paged.Items
                .Select(m => new TenantMemberDto(
                    m.UserId,
                    m.Email,
                    m.DisplayName,
                    m.Status,
                    assignments
                        .Where(a => a.UserId == m.UserId)
                        .GroupBy(a => new { a.RoleId, a.RoleName })
                        .OrderBy(g => g.Key.RoleName)
                        .Select(g => new MemberRoleDto(g.Key.RoleId, g.Key.RoleName, g.Select(a => a.Source).OrderBy(s => s).ToList()))
                        .ToList()))
                .ToList(),
            PageNumber = paged.PageNumber,
            PageSize = paged.PageSize,
            TotalRecords = paged.TotalRecords
        });
    }

    /// <inheritdoc />
    public async Task<OperationResult<PaginatedData<MemberCandidateDto>>> ListCandidatesAsync(
        IReadOnlyCollection<ScopeRef> from, ScopeRef target, FilterParams filterParams, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(filterParams);
        var fromScopes = from.ToHashSet();
        var fromIds = fromScopes.Select(s => s.ScopeId).Distinct().ToList();
        var targetLevel = target.LevelId;
        var targetScope = target.ScopeId;
        var present = Memberships
            .Where(m => m.LevelId == targetLevel && m.ScopeId == targetScope && m.Status != MembershipStatus.Inactive)
            .Select(m => m.UserId);
        // Scope ids are unique across levels, so the id alone picks the scope; the pair is checked below
        var eligible = Memberships
            .Where(m => fromIds.Contains(m.ScopeId) && m.Status == MembershipStatus.Active)
            .Select(m => m.UserId);
        var options = new ListQueryOptions<User>
        {
            Fields = new ListFieldMap<User>()
                .Sort("email", u => u.Email)
                .Sort("displayName", u => u.DisplayName)
                .Search(u => u.Email, u => u.DisplayName),
            DefaultOrder = q => q.OrderBy(u => u.Email),
            TieBreaker = u => u.Id
        };
        var paged = await _context.Set<User>().AsNoTracking()
            .Where(u => u.IsActive && u.MergedIntoUserId == null && eligible.Contains(u.Id) && !present.Contains(u.Id))
            .ToPagedListAsync(filterParams, u => new { u.Id, u.Email, u.DisplayName }, options, cancellationToken);
        var userIds = paged.Items.Select(u => u.Id).ToList();
        var memberOf = (await Memberships.AsNoTracking()
                .Where(m => userIds.Contains(m.UserId) && fromIds.Contains(m.ScopeId) && m.Status == MembershipStatus.Active)
                .Select(m => new { m.UserId, m.LevelId, m.ScopeId })
                .ToListAsync(cancellationToken))
            .Where(m => fromScopes.Contains(new ScopeRef(m.LevelId, m.ScopeId)))
            .ToList();
        return OperationResult<PaginatedData<MemberCandidateDto>>.Ok(new PaginatedData<MemberCandidateDto>
        {
            Items = paged.Items
                .Select(u => new MemberCandidateDto(
                    u.Id, u.Email, u.DisplayName, memberOf.Where(m => m.UserId == u.Id).Select(m => m.ScopeId).ToList()))
                .ToList(),
            PageNumber = paged.PageNumber,
            PageSize = paged.PageSize,
            TotalRecords = paged.TotalRecords
        });
    }

    /// <inheritdoc />
    public async Task<OperationResult<MembershipDto>> AddAsync(MembershipDto membership, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(membership);
        if (membership.ParentMembershipId is { } parentId
            && !await Memberships.AnyAsync(m => m.Id == parentId && m.UserId == membership.UserId, cancellationToken))
        {
            return OperationResult<MembershipDto>.BadRequest("The parent membership is not this user's.");
        }

        // Guid.Empty: the id is generated (UUID v7)
        var entity = AuthMembershipMapper.ToEntity(membership with { Id = Guid.Empty });
        Memberships.Add(entity);
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The expected cause is the unique (user, level, scope) key: a concurrent add; the caller re-reads
            _context.Entry(entity).State = EntityState.Detached;
            return OperationResult<MembershipDto>.Fail("The membership already exists.", 409, ErrorCodes.Conflict);
        }

        return OperationResult<MembershipDto>.Ok(AuthMembershipMapper.ToMembershipDto(entity), statusCode: 201);
    }

    /// <inheritdoc />
    public async Task<OperationResult> SetStatusAsync(Guid membershipId, MembershipStatus status, CancellationToken cancellationToken = default)
    {
        var updated = await Memberships
            .Where(m => m.Id == membershipId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.Status, status)
                .SetProperty(m => m.UpdatedAt, DateTime.UtcNow), cancellationToken);

        return updated == 0 ? OperationResult.NotFound("Membership not found.") : OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult> SetParentAsync(Guid membershipId, Guid? parentMembershipId, CancellationToken cancellationToken = default)
    {
        var membership = await Memberships.AsNoTracking().FirstOrDefaultAsync(m => m.Id == membershipId, cancellationToken);
        if (membership is null)
        {
            return OperationResult.NotFound("Membership not found.");
        }
        if (parentMembershipId is { } parentId
            && (parentId == membershipId
                || !await Memberships.AnyAsync(m => m.Id == parentId && m.UserId == membership.UserId, cancellationToken)))
        {
            return OperationResult.BadRequest("The parent membership is not this user's.");
        }
        await Memberships
            .Where(m => m.Id == membershipId)
            .ExecuteUpdateAsync(s => s
                .SetProperty(m => m.ParentMembershipId, parentMembershipId)
                .SetProperty(m => m.UpdatedAt, DateTime.UtcNow), cancellationToken);
        return OperationResult.Ok();
    }

    /// <inheritdoc />
    public async Task<OperationResult<List<MembershipDto>>> GetSubtreeAsync(
        Guid userId, Guid membershipId, CancellationToken cancellationToken = default)
    {
        var ids = await _tree.GetSubtreeIdsAsync(userId, membershipId, cancellationToken);
        if (ids.Count == 0)
        {
            return OperationResult<List<MembershipDto>>.Ok([]);
        }

        var byId = (await Memberships.AsNoTracking().Where(m => ids.Contains(m.Id)).ToListAsync(cancellationToken))
            .ToDictionary(m => m.Id);
        return OperationResult<List<MembershipDto>>.Ok(ids
            .Where(byId.ContainsKey)
            .Select(id => AuthMembershipMapper.ToMembershipDto(byId[id]))
            .ToList());
    }

    /// <inheritdoc />
    public Task<List<Guid>> LockAsync(IReadOnlyList<Guid> membershipIds, CancellationToken cancellationToken = default)
        => _tree.LockAsync(membershipIds, cancellationToken);
}
