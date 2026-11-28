using GroundUp.Auth.Core.Dtos;
using GroundUp.Auth.Data.Abstractions;
using GroundUp.Core.Results;
using Microsoft.EntityFrameworkCore;

namespace GroundUp.Auth.Data.Postgres;

/// <summary>
/// Postgres implementation of <see cref="ITenantAncestryQuery"/> (GU-103): one recursive query over
/// <c>AuthTenants.ParentTenantId</c>, limited to <see cref="ITenantAncestryQuery.MaxDepth"/> levels,
/// so a cycle in hand-edited data cannot make it loop. Raw SQL ignores the soft-delete filter on
/// purpose: deleted tenants stay in the chain.
/// </summary>
public sealed class TenantAncestryQuery : ITenantAncestryQuery
{
    private readonly AuthDbContext _context;

    /// <summary>
    /// Initializes a new instance of <see cref="TenantAncestryQuery"/>.
    /// </summary>
    /// <param name="context">The auth database context.</param>
    public TenantAncestryQuery(AuthDbContext context)
    {
        _context = context;
    }

    /// <inheritdoc />
    public async Task<OperationResult<TenantChainDto>> GetChainAsync(Guid tenantId, CancellationToken cancellationToken = default)
    {
        const int lastDepth = ITenantAncestryQuery.MaxDepth - 1;

        var rows = await _context.Database
            .SqlQuery<ChainRow>($"""
                WITH RECURSIVE chain AS (
                    SELECT "Id", "ParentTenantId", 0 AS "Depth"
                    FROM "AuthTenants"
                    WHERE "Id" = {tenantId}
                    UNION ALL
                    SELECT t."Id", t."ParentTenantId", c."Depth" + 1
                    FROM "AuthTenants" t
                    JOIN chain c ON t."Id" = c."ParentTenantId"
                    WHERE c."Depth" < {lastDepth}
                )
                SELECT "Id", "ParentTenantId", "Depth" FROM chain
                """)
            .ToListAsync(cancellationToken);

        var ordered = rows.OrderBy(r => r.Depth).ToList();
        var isComplete = ordered.Count == 0 || ordered[^1].ParentTenantId is null;
        return OperationResult<TenantChainDto>.Ok(new TenantChainDto(ordered.Select(r => r.Id).ToList(), isComplete));
    }

    /// <summary>One row of the recursive query.</summary>
    internal sealed class ChainRow
    {
        public Guid Id { get; set; }

        public Guid? ParentTenantId { get; set; }

        public int Depth { get; set; }
    }
}
