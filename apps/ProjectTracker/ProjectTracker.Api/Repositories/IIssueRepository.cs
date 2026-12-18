using GroundUp.Core.Models;
using GroundUp.Core.Results;
using GroundUp.Data.Abstractions;
using ProjectTracker.Api.Dtos;

namespace ProjectTracker.Api.Repositories;

/// <summary>
/// The issues of the current organization (GU-92). Every DTO it returns carries the key with the project's
/// current key. <see cref="IBaseRepository{TDto}.AddAsync"/> gives the issue the project's next number.
/// </summary>
public interface IIssueRepository : IBaseRepository<IssueDto>
{
    /// <summary>
    /// A page of one project's issues. A search term of the form <c>WEB-12</c> or <c>12</c> finds issue 12; any
    /// other term searches the title.
    /// </summary>
    Task<OperationResult<PaginatedData<IssueDto>>> ListAsync(Guid projectId, FilterParams filter, CancellationToken cancellationToken = default);

    /// <summary>The issue with <paramref name="number"/> in the project that has or had <paramref name="projectKey"/> (upper case); 404 when there is none.</summary>
    Task<OperationResult<IssueDto>> FindByKeyAsync(string projectKey, int number, CancellationToken cancellationToken = default);
}
