using GroundUp.Core.Abstractions;
using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Security.Repositories;
using GroundUp.Tests.Host.Data;

namespace GroundUp.Tests.Host.Documents;

/// <summary>Documents, filtered by the tenant and by object-level grants (GU-40).</summary>
public class DocumentRepository : BaseSecuredRepository<Document, DocumentDto>
{
    public DocumentRepository(HostDbContext context, ITenantContext tenantContext, RecordSecurity security)
        : base(context, tenantContext, DocumentMapper.ToDto, DocumentMapper.ToEntity, security)
    {
    }

    /// <summary>A team's documents the caller may read: the list names its scope.</summary>
    public Task<OperationResult<PaginatedData<DocumentDto>>> ListInTeamAsync(Guid teamId, FilterParams filter, CancellationToken ct = default)
        => GetAllInScopesAsync(filter, [teamId], q => q.Where(d => d.TeamId == teamId), ct);
}
