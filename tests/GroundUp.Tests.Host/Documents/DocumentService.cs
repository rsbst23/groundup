using GroundUp.Core.Models;
using GroundUp.Core.Results;

namespace GroundUp.Tests.Host.Documents;

/// <summary>Documents for the controller; the repository decides who sees and changes what (GU-40).</summary>
public class DocumentService
{
    private readonly DocumentRepository _repository;

    public DocumentService(DocumentRepository repository)
    {
        _repository = repository;
    }

    public Task<OperationResult<PaginatedData<DocumentDto>>> ListAsync(Guid? teamId, FilterParams filter, CancellationToken ct = default)
        => teamId is Guid team ? _repository.ListInTeamAsync(team, filter, ct) : _repository.GetAllAsync(filter, ct);

    public Task<OperationResult<DocumentDto>> GetByIdAsync(Guid id, CancellationToken ct = default) => _repository.GetByIdAsync(id, ct);

    public Task<OperationResult<DocumentDto>> AddAsync(DocumentDto dto, CancellationToken ct = default) => _repository.AddAsync(dto, ct);

    public Task<OperationResult<DocumentDto>> UpdateAsync(Guid id, DocumentDto dto, CancellationToken ct = default) => _repository.UpdateAsync(id, dto, ct);

    public Task<OperationResult> DeleteAsync(Guid id, CancellationToken ct = default) => _repository.DeleteAsync(id, ct);

    public Task<OperationResult<IReadOnlyList<Guid>>> AllowedAsync(string permission, IReadOnlyCollection<Guid> ids, CancellationToken ct = default)
        => _repository.AllowedAsync(permission, ids, ct);
}
