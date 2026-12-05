using GroundUp.Auth.Data.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Data.Postgres;

/// <summary>
/// Postgres implementation of <see cref="IMembershipTreeQuery"/> (GU-105): a recursive query over
/// <c>AuthMemberships.ParentMembershipId</c>, limited to <see cref="IMembershipTreeQuery.MaxDepth"/>
/// levels, and <c>FOR UPDATE</c> row locks.
/// </summary>
public sealed class MembershipTreeQuery : IMembershipTreeQuery
{
    private readonly AuthDbContext _context;

    /// <summary>
    /// Initializes a new instance of the <see cref="MembershipTreeQuery"/> class.
    /// </summary>
    /// <param name="context">The auth database context.</param>
    public MembershipTreeQuery(AuthDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<List<Guid>> GetSubtreeIdsAsync(Guid userId, Guid membershipId, CancellationToken cancellationToken = default)
    {
        const int lastDepth = IMembershipTreeQuery.MaxDepth - 1;
        var rows = await _context.Database
            .SqlQuery<TreeRow>($"""
                WITH RECURSIVE tree AS (
                    SELECT "Id", 0 AS "Depth"
                    FROM "AuthMemberships"
                    WHERE "Id" = {membershipId} AND "UserId" = {userId}
                    UNION ALL
                    SELECT m."Id", t."Depth" + 1
                    FROM "AuthMemberships" m
                    JOIN tree t ON m."ParentMembershipId" = t."Id"
                    WHERE t."Depth" < {lastDepth}
                )
                SELECT "Id", "Depth" FROM tree
                """)
            .ToListAsync(cancellationToken);

        return rows.OrderBy(r => r.Depth).ThenBy(r => r.Id).Select(r => r.Id).ToList();
    }

    /// <inheritdoc />
    public async Task<List<Guid>> LockAsync(IReadOnlyList<Guid> membershipIds, CancellationToken cancellationToken = default)
    {
        if (membershipIds.Count == 0)
        {
            return [];
        }

        var ids = membershipIds.ToArray();
        return await _context.Database
            .SqlQuery<Guid>($"""
                SELECT "Id" AS "Value"
                FROM "AuthMemberships"
                WHERE "Id" = ANY({ids})
                ORDER BY array_position({ids}, "Id")
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
    }

    /// <summary>One row of the recursive query.</summary>
    internal sealed class TreeRow
    {
        public Guid Id { get; set; }

        public int Depth { get; set; }
    }
}
